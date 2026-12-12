#include "petlibrary.h"

#include "petcatalog.h"
#include "petconfig.h"
#include "quotepack.h"

#include <QCoreApplication>
#include <QFile>
#include <QFileDialog>
#include <QImage>
#include <QJsonDocument>
#include <QMessageBox>
#include <QRegularExpression>
#include <QSaveFile>
#include <QTemporaryDir>

namespace petlibrary {
namespace {
bool copyDirectory(const QString &sourcePath, const QString &destinationPath) {
    QDir source(sourcePath);
    if (!source.exists() || !QDir().mkpath(destinationPath))
        return false;
    const QFileInfoList entries = source.entryInfoList(
        QDir::AllEntries | QDir::NoDotAndDotDot | QDir::Hidden | QDir::System,
        QDir::Name | QDir::DirsFirst);
    for (const QFileInfo &entry : entries) {
        if (entry.isSymLink())
            continue;
        const QString destination = QDir(destinationPath).filePath(entry.fileName());
        if (entry.isDir()) {
            if (!copyDirectory(entry.absoluteFilePath(), destination))
                return false;
        } else if (!QFile::copy(entry.absoluteFilePath(), destination)) {
            return false;
        }
    }
    return true;
}

QString cleanName(QString name) {
    name.replace(QRegularExpression("[^A-Za-z0-9._-]"), "-");
    return name.isEmpty() ? QStringLiteral("pet") : name;
}

ImportResult entryError() {
    return {{}, {}, QCoreApplication::translate("SettingsDialog", "Could not create the pet library entry.")};
}

// Only publish a complete entry. A failed copy or write leaves the staging
// directory owned by QTemporaryDir, never an existing library entry.
ImportResult commitEntry(QDir library, QTemporaryDir &staging, const QString &name) {
    QString id = name;
    int suffix = 2;
    while (!petid::isSafe(id) || petcatalog::isBuiltin(id) || library.exists(id))
        id = name + QStringLiteral("-%1").arg(suffix++);
    if (!library.rename(staging.path(), library.filePath(id)))
        return entryError();
    staging.setAutoRemove(false);
    return {id, name, {}};
}
} // namespace

ImportResult importFiles(const QString &library, const QString &configPath, const QString &spritePath) {
    QFile config(configPath);
    if (!config.open(QIODevice::ReadOnly))
        return {{}, {}, QCoreApplication::translate("SettingsDialog", "Could not read the selected configuration.")};
    const auto document = QJsonDocument::fromJson(config.readAll());
    if (!document.isObject())
        return {{}, {}, QCoreApplication::translate("SettingsDialog", "The configuration is not valid JSON.")};
    auto definition = document.object();
    const QImage image(spritePath);
    if (image.isNull())
        return {{}, {}, QCoreApplication::translate("SettingsDialog", "The selected image could not be loaded.")};
    const QSize size = petconfig::importSize(definition);
    if (size.isEmpty() || size.width() > image.width() || size.height() > image.height())
        return {{}, {}, QCoreApplication::translate("SettingsDialog", "frameWidth/frameHeight (or cell.width/cell.height) must fit the selected spritesheet.")};

    const QString name = cleanName(definition.value("name").toString(QFileInfo(configPath).completeBaseName()).trimmed());
    if (!QDir().mkpath(library)) return entryError();
    QTemporaryDir staging(QDir(library).filePath(".import-XXXXXX"));
    if (!staging.isValid()) return entryError();
    const QString sprite = QStringLiteral("spritesheet.") + QFileInfo(spritePath).suffix().toLower();
    if (!QFile::copy(spritePath, staging.filePath(sprite)))
        return {{}, {}, QCoreApplication::translate("SettingsDialog", "Could not copy the spritesheet.")};
    definition.insert("sprite", sprite);
    definition.remove("spriteSheet");
    if (!definition.contains("name")) definition.insert("name", name);
    QSaveFile output(staging.filePath("pet.json"));
    const QByteArray bytes = QJsonDocument(definition).toJson();
    if (!output.open(QIODevice::WriteOnly) || output.write(bytes) != bytes.size() || !output.commit())
        return {{}, {}, QCoreApplication::translate("SettingsDialog", "Could not save pet.json.")};
    return commitEntry(QDir(library), staging, name);
}

ImportResult importFolder(const QString &library, const QString &source) {
    if (!QFileInfo::exists(QDir(source).filePath("pet.json")))
        return {{}, {}, QCoreApplication::translate("SettingsDialog", "The selected folder must contain pet.json.")};
    if (!QDir().mkpath(library)) return entryError();
    QTemporaryDir staging(QDir(library).filePath(".import-XXXXXX"));
    if (!staging.isValid()) return entryError();
    // Reject copying a folder into itself, including via a different path to the same directory.
    const auto relative = QDir(QDir(source).canonicalPath()).relativeFilePath(QDir(staging.path()).canonicalPath());
    if ((!QDir::isAbsolutePath(relative) && !relative.startsWith("../")) || !copyDirectory(source, staging.path()))
        return {{}, {}, QCoreApplication::translate("SettingsDialog", "Could not copy the pet folder.")};
    return commitEntry(QDir(library), staging, cleanName(QFileInfo(source).fileName()));
}

ImportResult chooseAndImport(QWidget *parent, Source source) {
    ImportResult result;
    if (source == Source::Folder) {
        const QString folder = QFileDialog::getExistingDirectory(parent, QCoreApplication::translate("SettingsDialog", "Import a pet folder"));
        if (folder.isEmpty()) return {};
        result = importFolder(petcatalog::libraryPath(), folder);
    } else {
        const QString config = QFileDialog::getOpenFileName(parent, QCoreApplication::translate("SettingsDialog", "Select pet.json"), {},
            QCoreApplication::translate("SettingsDialog", "Pet configuration (pet.json *.json);;JSON files (*.json)"));
        if (config.isEmpty()) return {};
        const QString sprite = QFileDialog::getOpenFileName(parent, QCoreApplication::translate("SettingsDialog", "Select spritesheet"),
            QFileInfo(config).absolutePath(), QCoreApplication::translate("SettingsDialog", "Images (*.png *.webp *.jpg *.jpeg *.bmp)"));
        if (sprite.isEmpty()) return {};
        result = importFiles(petcatalog::libraryPath(), config, sprite);
    }
    if (!result.error.isEmpty())
        QMessageBox::warning(parent, QCoreApplication::translate("SettingsDialog", "Import failed"), result.error);
    return result;
}

bool confirmDelete(QWidget *parent, const QString &id) {
    return petid::isSafe(id) && !petcatalog::isBuiltin(id) &&
        QMessageBox::question(parent, QCoreApplication::translate("SettingsDialog", "Delete pet"),
            QCoreApplication::translate("SettingsDialog", "Remove %1 from your pet library? This cannot be undone.").arg(id)) == QMessageBox::Yes;
}

void removePet(const QString &id) {
    if (!petid::isSafe(id) || petcatalog::isBuiltin(id)) return;
    QDir(petcatalog::directory(id)).removeRecursively();
    QuotePack::removeForPet(id);
}

} // namespace petlibrary
