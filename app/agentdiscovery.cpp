#include "agentdiscovery.h"

#include "agentregistry.h"

#include <QDir>
#include <QFile>
#include <QFileInfo>
#include <QJsonArray>
#include <QJsonDocument>
#include <QJsonObject>
#include <QRegularExpression>

#ifdef Q_OS_WIN
#include "agentdesktop_win.h"
#include <QSettings>
#endif

namespace {
const auto subdirs = QDir::Dirs | QDir::NoDotAndDotDot;

class UserDirectory {
public:
    explicit UserDirectory(const QDir &home) : home_(home.absolutePath()), canonicalHome_(home.canonicalPath()) {}

    bool contains(const QString &path) const {
        if (!isValid() || !QDir::isAbsolutePath(path)) return false;
        const QString absolute = QDir::cleanPath(QDir::fromNativeSeparators(path));
        if (!within(absolute, home_) && !within(absolute, canonicalHome_)) return false;
        return within(QFileInfo(absolute).canonicalFilePath(), canonicalHome_);
    }

    bool isValid() const { return !canonicalHome_.isEmpty(); }

private:
    static bool within(const QString &path, const QString &parent) {
#ifdef Q_OS_WIN
        constexpr auto sensitivity = Qt::CaseInsensitive;
#else
        constexpr auto sensitivity = Qt::CaseSensitive;
#endif
        const QString prefix = parent.endsWith('/') ? parent : parent + '/';
        return path.compare(parent, sensitivity) == 0 || path.startsWith(prefix, sensitivity);
    }

    QString home_;
    QString canonicalHome_;
};

QString absolutePath(QString path, const QString &home, const QProcessEnvironment &env) {
    path = path.trimmed();
    if ((path.startsWith('"') && path.endsWith('"')) || (path.startsWith('\'') && path.endsWith('\'')))
        path = path.mid(1, path.size() - 2);
    static const QRegularExpression variable(R"(\$\{(\w+)\}|\$(\w+)|%(\w+)%)");
    auto it = variable.globalMatch(path);
    QString expanded;
    qsizetype offset = 0;
    while (it.hasNext()) {
        const auto match = it.next();
        QString name = match.captured(1);
        if (name.isEmpty()) name = match.captured(2);
        if (name.isEmpty()) name = match.captured(3);
        if (name != "HOME" && !env.contains(name)) return {};
        expanded += path.mid(offset, match.capturedStart() - offset);
        expanded += name == "HOME" ? home : env.value(name);
        offset = match.capturedEnd();
    }
    expanded = QDir::fromNativeSeparators(expanded + path.mid(offset));
    if (expanded == "~" || expanded.startsWith("~/"))
        expanded.replace(0, 1, home);
    return QDir::isAbsolutePath(expanded) ? QDir::cleanPath(expanded) : QString{};
}

QByteArray readMetadata(const QString &path) {
    QFile file(path);
    if (!file.open(QIODevice::ReadOnly) || file.size() > 256 * 1024)
        return {};
    return file.readAll();
}

QString npmPrefix(const QString &home, const QProcessEnvironment &env, const UserDirectory &profile) {
    const QString prefix = env.value("npm_config_prefix", env.value("NPM_CONFIG_PREFIX"));
    if (!prefix.isEmpty()) return absolutePath(prefix, home, env);
    const QString config = env.value("npm_config_userconfig",
                                     env.value("NPM_CONFIG_USERCONFIG", QDir(home).filePath(".npmrc")));
    const QString configPath = absolutePath(config, home, env);
    if (!profile.contains(configPath)) return {};
    static const QRegularExpression setting(R"(^[ \t]*prefix[ \t]*=[ \t]*([^\r\n]+))",
                                             QRegularExpression::MultilineOption);
    return absolutePath(setting.match(QString::fromUtf8(readMetadata(configPath))).captured(1),
                        home, env);
}

QString knownKey(const QString &label) {
    const QString token = agentAppToken(label);
    if (token == "qoderlauncher") return QStringLiteral("qoder");
    if (token == "qodercnlauncher") return QStringLiteral("qodercn");
    if (token == "traecn" || token == "qodercli" || token == "dsh") {
        if (token == "qodercli") return QStringLiteral("qoder");
        if (token == "dsh") return QStringLiteral("deepseekharness");
        return token;
    }
    if (token == "command") return {}; // A generic system command on Unix.
    const auto *agent = agentDefinitionFor(token);
    return agent ? agent->key : QString{};
}

bool identifiesAgent(QString text) {
    text.replace('-', ' ').replace('_', ' ');
    static const QRegularExpression description(
        QStringLiteral(R"(\b(?:coding|code|ai|llm)\s+(?:cli\s+)?agent\b|\b(?:ai|coding)\s+(?:coding\s+)?assistant\b|\bagentic\s+coding\b|\bai\s+pair\s+programming\b|编程助手|编程智能体|编码智能体)"),
        QRegularExpression::CaseInsensitiveOption);
    return description.match(text).hasMatch();
}

bool describesAgent(const QString &description) {
    // The introductory description should describe the executable itself. Phrases
    // such as "a dashboard for tracking AI coding assistant usage" are about a dependency.
    static const QRegularExpression purpose(QStringLiteral(R"(\b(?:for|to|with|that)\b)"),
                                            QRegularExpression::CaseInsensitiveOption);
    const auto clause = purpose.match(description);
    const QString lead = clause.hasMatch() ? description.left(clause.capturedStart()) : description;
    return identifiesAgent(lead);
}

void record(agentdiscovery::Result &result, const QString &command, const QString &name,
            const QString &description = {}) {
    QString key = knownKey(command);
    if (key.isEmpty()) key = knownKey(name.section('/', -1));
    if (!key.isEmpty()) {
        result.known.insert(key);
        if (key == "workbuddy") {
            const QString product = agentAppToken(name.section('/', -1));
            const QString edition = product == "workbuddy" || product == "workbuddyai"
                ? product : agentAppToken(command);
            if (edition == "workbuddy" || edition == "workbuddyai")
                result.workBuddyEditions.insert(edition);
        }
        return;
    }
    if (!identifiesAgent(command) && !identifiesAgent(name) && !describesAgent(description)) return;
    key = agentAppToken(command);
    if (key.isEmpty() || name.size() > 120 || result.external.values().contains(name)) return;
    if (!result.external.contains(key) || name != command)
        result.external.insert(key, name);
}

QString launcherName(const QFileInfo &file) {
    if (!file.isFile()) return {};
#ifdef Q_OS_WIN
    static const QStringList extensions{"exe", "cmd", "bat", "com"};
    return extensions.contains(file.suffix().toLower()) ? file.completeBaseName() : QString{};
#else
    return file.isExecutable() ? file.fileName() : QString{};
#endif
}

void scanLaunchers(const QString &path, const UserDirectory &profile, agentdiscovery::Result &result) {
    if (!profile.contains(path)) return;
    for (const auto &file : QDir(path).entryInfoList(QDir::Files | QDir::System)) {
        const QString command = launcherName(file);
        if (!command.isEmpty() && profile.contains(file.absoluteFilePath())) record(result, command, command);
    }
}

void scanNodePackage(const QDir &package, const UserDirectory &profile, agentdiscovery::Result &result) {
    const QString manifestPath = package.filePath("package.json");
    if (!profile.contains(manifestPath)) return;
    const auto manifest = QJsonDocument::fromJson(readMetadata(manifestPath)).object();
    const QString name = manifest.value("name").toString();
    if (name.isEmpty()) return;
    QString description = manifest.value("description").toString();
    for (const auto &keyword : manifest.value("keywords").toArray()) {
        if (identifiesAgent(keyword.toString())) {
            description.prepend(keyword.toString() + ' ');
            break;
        }
    }
    const auto bin = manifest.value("bin");
    const QJsonObject launchers = bin.isString() ? QJsonObject{{name.section('/', -1), bin}} : bin.toObject();
    for (auto it = launchers.begin(); it != launchers.end(); ++it) {
        const QString target = QDir::cleanPath(it.value().toString());
        const QString launcher = package.filePath(target);
        if (!QDir::isAbsolutePath(target) && !target.startsWith("../") &&
            QFileInfo(launcher).isFile() && profile.contains(launcher))
            record(result, it.key(), name, description);
    }
}

void scanNodeModules(const QString &path, const UserDirectory &profile, agentdiscovery::Result &result) {
    if (!profile.contains(path)) return;
    for (const auto &entry : QDir(path).entryInfoList(subdirs)) {
        if (!profile.contains(entry.absoluteFilePath())) continue;
        if (entry.fileName().startsWith('@')) {
            for (const auto &package : QDir(entry.absoluteFilePath()).entryInfoList(subdirs))
                scanNodePackage(QDir(package.absoluteFilePath()), profile, result);
        } else {
            scanNodePackage(QDir(entry.absoluteFilePath()), profile, result);
        }
    }
}

QString pythonSummary(const QDir &environment, const QString &package, const UserDirectory &profile) {
    QStringList roots{environment.filePath("Lib/site-packages")};
    const QDir lib(environment.filePath("lib"));
    if (profile.contains(lib.absolutePath())) {
        for (const auto &python : lib.entryInfoList({"python*"}, subdirs))
            roots << QDir(python.absoluteFilePath()).filePath("site-packages");
    }
    const QString pattern = QString(package).replace('-', '_') + "-*.dist-info";
    for (const auto &root : roots) {
        if (!profile.contains(root)) continue;
        for (const auto &info : QDir(root).entryInfoList({pattern}, subdirs)) {
            const QString metadata = QDir(info.absoluteFilePath()).filePath("METADATA");
            if (!profile.contains(metadata)) continue;
            const auto headers = readMetadata(metadata).split('\n');
            for (const auto &line : headers) {
                if (line.trimmed().isEmpty()) break;
                if (line.startsWith("Summary:")) return QString::fromUtf8(line.mid(8).trimmed());
            }
        }
    }
    return {};
}

void scanPythonTools(const QString &path, const QString &receipt, const UserDirectory &profile, agentdiscovery::Result &result) {
    if (!profile.contains(path)) return;
    for (const auto &tool : QDir(path).entryInfoList(subdirs)) {
        const QDir venv(tool.absoluteFilePath());
        const QString recordPath = venv.filePath(receipt);
        if (!QFileInfo(recordPath).isFile() || !profile.contains(recordPath)) continue;
#ifdef Q_OS_WIN
        const QString bin = venv.filePath("Scripts");
#else
        const QString bin = venv.filePath("bin");
#endif
        const QString name = tool.fileName();
        if (!profile.contains(bin)) continue;
        const QString summary = pythonSummary(venv, name, profile);
        for (const auto &file : QDir(bin).entryInfoList(QDir::Files | QDir::System)) {
            const QString command = launcherName(file);
            if (command.isEmpty() || !profile.contains(file.absoluteFilePath())) continue;
            // Virtual environments can also ship entry points from dependencies.
            if (agentAppToken(command) == agentAppToken(name) ||
                name.startsWith(command + '-', Qt::CaseInsensitive))
                record(result, command, name, summary);
        }
    }
}

#ifdef Q_OS_WIN
void scanWindowsRegistrations(const UserDirectory &profile, agentdiscovery::Result &result) {
    QSettings paths(QStringLiteral("HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\App Paths"), QSettings::NativeFormat);
    for (const auto &key : paths.childGroups()) {
        paths.beginGroup(key);
        const QFileInfo executable(paths.value("Default").toString());
        paths.endGroup();
        if (!profile.contains(executable.filePath())) continue;
        const QString name = launcherName(executable);
        if (!name.isEmpty()) record(result, name, name);
    }
    QSettings installed(QStringLiteral("HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall"), QSettings::NativeFormat);
    for (const auto &key : installed.childGroups()) {
        installed.beginGroup(key);
        const QString location = installed.value("InstallLocation").toString();
        installed.endGroup();
        if (QDir::isAbsolutePath(location)) scanLaunchers(location, profile, result);
    }
}
#endif
}

agentdiscovery::Result agentdiscovery::scanUserInstallations(const QString &home,
                                                            const QProcessEnvironment &env) {
    Result result;
    const QDir user(home);
    const UserDirectory profile(user);
    if (!profile.isValid()) return result;
    const auto path = [&](const char *name, const QString &fallback = {}) {
        return absolutePath(env.value(QLatin1String(name), fallback), home, env);
    };
    const QString data = path("XDG_DATA_HOME", user.filePath(".local/share"));
    const QString bun = path("BUN_INSTALL", user.filePath(".bun"));
#ifdef Q_OS_WIN
    const QString roaming = path("APPDATA", user.filePath("AppData/Roaming"));
    const QString local = path("LOCALAPPDATA", user.filePath("AppData/Local"));
    const QString pnpm = path("PNPM_HOME", QDir(local).filePath("pnpm"));
    const QString pipxHome = QDir(local).filePath("pipx/pipx");
    const QString uvHome = QDir(roaming).filePath("uv/data/tools");
#elif defined(Q_OS_MACOS)
    const QString pnpm = path("PNPM_HOME", user.filePath("Library/pnpm"));
    const QString pipxHome = user.filePath("Library/Application Support/pipx");
    const QString uvHome = QDir(data).filePath("uv/tools");
#else
    const QString pnpm = path("PNPM_HOME", QDir(data).filePath("pnpm"));
    const QString pipxHome = QDir(data).filePath("pipx");
    const QString uvHome = QDir(data).filePath("uv/tools");
#endif
    QStringList bins{user.filePath(".local/bin"), user.filePath("bin"), user.filePath(".cargo/bin"),
                     path("PIPX_BIN_DIR"), path("UV_TOOL_BIN_DIR"), pnpm};
    // Per-tool home directories often install a launcher into their own bin directory.
    for (const auto &toolHome : user.entryInfoList({".*"}, subdirs | QDir::Hidden))
        bins << QDir(toolHome.absoluteFilePath()).filePath("bin");
    QStringList modules;
    if (!bun.isEmpty()) {
        bins << QDir(bun).filePath("bin");
        modules << QDir(bun).filePath("install/global/node_modules");
    }
    if (profile.contains(pnpm)) {
        bins << QDir(pnpm).filePath("bin");
        const QDir store(QDir(pnpm).filePath("global"));
        for (const auto &group : store.entryInfoList(subdirs)) {
            if (!profile.contains(group.absoluteFilePath())) continue;
            const QDir groupDir(group.absoluteFilePath());
            modules << groupDir.filePath("node_modules");
            for (const auto &install : groupDir.entryInfoList(subdirs))
                modules << QDir(install.absoluteFilePath()).filePath("node_modules");
        }
    }
    const QString volta = path("VOLTA_HOME", user.filePath(".volta"));
    if (!volta.isEmpty()) bins << QDir(volta).filePath("bin");

    QStringList prefixes{npmPrefix(home, env, profile), user.filePath(".npm-global"), user.filePath(".local")};
#ifdef Q_OS_WIN
    prefixes << QDir(roaming).filePath("npm");
    const QString scoop = path("SCOOP", user.filePath("scoop"));
    if (!scoop.isEmpty()) bins << QDir(scoop).filePath("shims");
#endif
    const QString nvm = path("NVM_DIR", user.filePath(".nvm"));
    const QString nvmVersions = QDir(nvm).filePath("versions/node");
    if (profile.contains(nvmVersions)) {
        for (const auto &version : QDir(nvmVersions).entryInfoList(subdirs))
            prefixes << version.absoluteFilePath();
    }
    const QString nvmWindows = path("NVM_HOME");
    if (profile.contains(nvmWindows)) {
        for (const auto &version : QDir(nvmWindows).entryInfoList({"v*"}, subdirs))
            prefixes << version.absoluteFilePath();
    }
    for (const auto &prefix : prefixes) {
        if (prefix.isEmpty()) continue;
        const QDir root(prefix);
#ifdef Q_OS_WIN
        bins << prefix;
#else
        bins << root.filePath("bin");
#endif
        modules << root.filePath("node_modules") << root.filePath("lib/node_modules");
    }
    for (const auto &entry : env.value("PATH").split(QDir::listSeparator(), Qt::SkipEmptyParts)) {
        const QString bin = absolutePath(entry, home, env);
        const auto components = bin.toLower().split('/');
        if (!bin.isEmpty() && !components.contains("node_modules") && !components.contains(".venv"))
            bins << bin;
    }
    bins.removeDuplicates();
    for (const auto &bin : bins) scanLaunchers(bin, profile, result);
    modules.removeDuplicates();
    for (const auto &module : modules) scanNodeModules(module, profile, result);

    const QString pipx = path("PIPX_HOME", pipxHome);
    if (!pipx.isEmpty()) scanPythonTools(QDir(pipx).filePath("venvs"), "pipx_metadata.json", profile, result);
    if (!env.contains("PIPX_HOME")) {
        scanPythonTools(user.filePath(".local/pipx/venvs"), "pipx_metadata.json", profile, result);
#ifdef Q_OS_WIN
        scanPythonTools(user.filePath("pipx/venvs"), "pipx_metadata.json", profile, result);
#endif
    }
    scanPythonTools(path("UV_TOOL_DIR", uvHome), "uv-receipt.toml", profile, result);

#ifdef Q_OS_WIN
    const QDir programs(QDir(local).filePath("Programs"));
    if (profile.contains(programs.absolutePath())) {
        for (const auto &program : programs.entryInfoList(subdirs))
            scanLaunchers(program.absoluteFilePath(), profile, result);
    }
#elif defined(Q_OS_MACOS)
    const QDir applications(user.filePath("Applications"));
    if (profile.contains(applications.absolutePath())) {
        for (const auto &app : applications.entryInfoList({"*.app"}, subdirs)) {
            const QDir bin(QDir(app.absoluteFilePath()).filePath("Contents/MacOS"));
            if (profile.contains(bin.absolutePath()) && !bin.entryInfoList(QDir::Files | QDir::Executable).isEmpty())
                record(result, app.completeBaseName(), app.completeBaseName());
        }
    }
#endif
    return result;
}

agentdiscovery::Result agentdiscovery::scan() {
    auto env = QProcessEnvironment::systemEnvironment();
#ifdef Q_OS_WIN
    // A new installation can update the user's PATH while At-Pet is open.
    const QSettings registry(QStringLiteral("HKEY_CURRENT_USER\\Environment"), QSettings::NativeFormat);
    env.insert("PATH", env.value("PATH") + QDir::listSeparator() + registry.value("Path").toString());
#endif
    const QDir user = QDir::home();
    auto result = scanUserInstallations(user.absolutePath(), env);
#ifdef Q_OS_WIN
    scanWindowsRegistrations(UserDirectory(user), result);
    addDesktopShortcuts(agentdesktop::folders(), result);
#endif
    return result;
}

#ifdef Q_OS_WIN
void agentdiscovery::addDesktopShortcuts(const QStringList &directories, Result &result) {
    static const QMap<QString, QString> desktopNames{
        {"doubao", "Doubao"}, {"xiaomimimo", "Xiaomi MiMo"},
    };
    QMap<QString, QString> inaccessible;
    for (const auto &target : agentdesktop::targets(directories)) {
        if (!target.package.isEmpty()) {
            record(result, target.package, target.package);
            continue;
        }
        const QString executable = QFileInfo(target.executable).completeBaseName();
        const QString product = target.product.isEmpty() ? executable : target.product;
        const QString token = agentAppToken(executable);
        if (target.accessDenied) {
            const auto *agent = agentDefinitionFor(knownKey(executable));
            if (agent) inaccessible.insert(agent->key, agent->displayName);
            else if (desktopNames.contains(token)) inaccessible.insert(token, desktopNames.value(token));
            else if (identifiesAgent(executable)) inaccessible.insert(token, executable);
            continue;
        }
        // These desktop apps are distinct from the similarly named CLI integrations.
        if (desktopNames.contains(token)) {
            result.external.insert(token, desktopNames.value(token));
        } else {
            record(result, executable, product);
        }
    }
    for (auto it = inaccessible.cbegin(); it != inaccessible.cend(); ++it) {
        if (result.known.contains(it.key()) || result.external.contains(it.key())) continue;
        result.external.insert(it.key(), it.value());
        result.inaccessibleDesktop.insert(it.key());
    }
}
#endif
