#include "agentdesktop_win.h"

#include <QByteArray>
#include <QDir>
#include <QFileInfo>
#include <QSet>

#include <qt_windows.h>
#include <appmodel.h>
#include <shlobj.h>
#include <winver.h>
#include <memory>

namespace {
// System.Link.TargetParsingPath is unavailable in some MinGW SDK headers.
constexpr PROPERTYKEY shortcutTargetParsingPath{
    {0xb9b4b3fc, 0x2b51, 0x4a42, {0xb5, 0xd8, 0x32, 0x41, 0x46, 0xaf, 0xcf, 0x25}}, 2,
};

template<class T> struct ComRelease {
    void operator()(T *value) const { value->Release(); }
};
template<class T> using ComPtr = std::unique_ptr<T, ComRelease<T>>;

struct ShellAllocation {
    void operator()(void *value) const { CoTaskMemFree(value); }
};

QString takeString(PWSTR value) {
    const std::unique_ptr<wchar_t, ShellAllocation> owned(value);
    return value ? QString::fromWCharArray(value) : QString{};
}

agentdesktop::ShortcutTarget localExecutable(QString target, const QDir &shortcutDirectory,
                                            const WIN32_FIND_DATAW *shortcutMetadata = nullptr) {
    if (target.isEmpty()) return {};
    const std::wstring raw = target.toStdWString();
    const DWORD size = ExpandEnvironmentStringsW(raw.c_str(), nullptr, 0);
    if (!size || size > 32768) return {};
    std::wstring expanded(size, L'\0');
    if (ExpandEnvironmentStringsW(raw.c_str(), expanded.data(), size) != size) return {};
    target = QDir::fromNativeSeparators(QString::fromWCharArray(expanded.c_str()));
    if (target.startsWith("//") || target.contains('*') || target.contains('?') ||
        !target.endsWith(".exe", Qt::CaseInsensitive)) return {};
    const QString path = QDir::cleanPath(shortcutDirectory.absoluteFilePath(target));
    if (path.startsWith("//")) return {};
    const std::wstring native = QDir::toNativeSeparators(path).toStdWString();
    DWORD attributes = GetFileAttributesW(native.c_str());
    if (attributes == INVALID_FILE_ATTRIBUTES) {
        const DWORD attributesError = GetLastError();
        WIN32_FIND_DATAW data{};
        const HANDLE file = FindFirstFileW(native.c_str(), &data);
        if (file == INVALID_HANDLE_VALUE) {
            if (attributesError == ERROR_ACCESS_DENIED && GetLastError() == ERROR_ACCESS_DENIED &&
                shortcutMetadata && shortcutMetadata->cFileName[0] &&
                !(shortcutMetadata->dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY))
                return {path, {}, {}, true};
            return {};
        }
        FindClose(file);
        attributes = data.dwFileAttributes;
    }
    if (attributes & FILE_ATTRIBUTE_DIRECTORY) return {};
    const QString canonical = QFileInfo(path).canonicalFilePath();
    if (canonical.startsWith("//")) return {};
    return {canonical.isEmpty() ? path : canonical, {}, {}};
}

QString registeredPackage(QString target) {
    target = QDir::fromNativeSeparators(target).section('/', -1);
    const QString family = target.section('!', 0, 0);
    const qsizetype publisher = family.lastIndexOf('_');
    if (!target.contains('!') || publisher < 1 || family.size() - publisher != 14) return {};
    const std::wstring name = family.toStdWString();
    UINT32 packages = 0;
    UINT32 length = 0;
    const LONG status = GetPackagesByPackageFamily(name.c_str(), &packages, nullptr, &length, nullptr);
    if (status != ERROR_INSUFFICIENT_BUFFER || packages == 0) return {};
    return family.left(publisher);
}

QString productName(const QString &executable) {
    const std::wstring path = QDir::toNativeSeparators(executable).toStdWString();
    DWORD unused = 0;
    const DWORD size = GetFileVersionInfoSizeW(path.c_str(), &unused);
    if (!size || size > 1024 * 1024) return {};
    QByteArray version(qsizetype(size), '\0');
    if (!GetFileVersionInfoW(path.c_str(), 0, size, version.data())) return {};
    struct Translation { WORD language; WORD encoding; };
    void *rawTranslations = nullptr;
    UINT length = 0;
    if (!VerQueryValueW(version.constData(), L"\\VarFileInfo\\Translation", &rawTranslations, &length)) return {};
    const auto *translations = static_cast<const Translation *>(rawTranslations);
    for (UINT i = 0; i < length / sizeof(Translation); ++i) {
        const auto translation = translations[i];
        const std::wstring key = QStringLiteral("\\StringFileInfo\\%1%2\\ProductName")
            .arg(translation.language, 4, 16, QLatin1Char('0'))
            .arg(translation.encoding, 4, 16, QLatin1Char('0')).toStdWString();
        void *value = nullptr;
        UINT characters = 0;
        if (VerQueryValueW(version.constData(), key.c_str(), &value, &characters) && characters > 1)
            return QString::fromWCharArray(static_cast<const wchar_t *>(value), characters - 1)
                .section(QChar(u'\0'), 0, 0).trimmed();
    }
    return {};
}

agentdesktop::ShortcutTarget readTarget(const QFileInfo &shortcut) {
    const std::wstring path = QDir::toNativeSeparators(shortcut.absoluteFilePath()).toStdWString();
    IShellLinkW *link = nullptr;
    if (FAILED(CoCreateInstance(CLSID_ShellLink, nullptr, CLSCTX_INPROC_SERVER, IID_IShellLinkW,
                                reinterpret_cast<void **>(&link)))) return {};
    const ComPtr<IShellLinkW> ownedLink(link);
    IPersistFile *persist = nullptr;
    if (FAILED(link->QueryInterface(IID_IPersistFile, reinterpret_cast<void **>(&persist)))) return {};
    const ComPtr<IPersistFile> ownedPersist(persist);
    if (FAILED(persist->Load(path.c_str(), STGM_READ))) return {};

    agentdesktop::ShortcutTarget inaccessible;
    for (const DWORD flags : {DWORD(SLGP_RAWPATH), DWORD(SLGP_RELATIVEPRIORITY), DWORD(0)}) {
        wchar_t raw[MAX_PATH]{};
        WIN32_FIND_DATAW metadata{};
        if (link->GetPath(raw, MAX_PATH, &metadata, flags) != S_OK) continue;
        auto target = localExecutable(QString::fromWCharArray(raw), shortcut.dir(), &metadata);
        if (target.executable.isEmpty()) continue;
        if (!target.accessDenied) {
            target.product = productName(target.executable);
            return target;
        }
        inaccessible = std::move(target);
    }

    // Shell namespace shortcuts, including Store apps, may have no file-system target.
    IShellItem2 *item = nullptr;
    if (SUCCEEDED(SHCreateItemFromParsingName(path.c_str(), nullptr, IID_IShellItem2, reinterpret_cast<void **>(&item)))) {
        const ComPtr<IShellItem2> ownedItem(item);
        PWSTR parsingPath = nullptr;
        if (SUCCEEDED(item->GetString(shortcutTargetParsingPath, &parsingPath))) {
            const QString target = takeString(parsingPath);
            auto executable = localExecutable(target, shortcut.dir());
            if (!executable.executable.isEmpty()) {
                executable.product = productName(executable.executable);
                return executable;
            }
            const QString package = registeredPackage(target);
            if (!package.isEmpty()) return {{}, {}, package};
        }
    }
    return inaccessible;
}
}

QStringList agentdesktop::folders() {
    QStringList paths;
    for (const auto *id : {&FOLDERID_Desktop, &FOLDERID_PublicDesktop}) {
        PWSTR folder = nullptr;
        if (SUCCEEDED(SHGetKnownFolderPath(*id, KF_FLAG_DEFAULT, nullptr, &folder)))
            paths << takeString(folder);
    }
    paths.removeDuplicates();
    return paths;
}

QVector<agentdesktop::ShortcutTarget> agentdesktop::targets(const QStringList &directories) {
    QVector<ShortcutTarget> result;
    const HRESULT initialization = CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
    if (FAILED(initialization) && initialization != RPC_E_CHANGED_MODE) return result;

    QSet<QString> seen;
    for (const auto &path : directories) {
        if (!QDir::isAbsolutePath(path) || QDir::fromNativeSeparators(path).startsWith("//")) continue;
        // Qt treats Windows .lnk files as symbolic links. Include them and
        // verify the executable or registered package in readTarget().
        const auto entries = QDir(path).entryInfoList({"*.lnk"}, QDir::Files | QDir::System);
        for (const auto &entry : entries) {
            const auto target = readTarget(entry);
            QString identity = (target.executable.isEmpty() ? target.package : target.executable).toCaseFolded();
            if (identity.isEmpty()) continue;
            if (target.accessDenied) identity.prepend("inaccessible:");
            if (seen.contains(identity)) continue;
            seen.insert(identity);
            result.append(target);
        }
    }
    if (SUCCEEDED(initialization)) CoUninitialize();
    return result;
}
