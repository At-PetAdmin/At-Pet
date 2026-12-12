#pragma once

#include <QString>

class QWidget;

namespace petlibrary {
enum class Source { Files, Folder };

struct ImportResult {
    QString id;
    QString name;
    QString error;
};

ImportResult importFiles(const QString &library, const QString &configPath, const QString &spritePath);
ImportResult importFolder(const QString &library, const QString &source);
ImportResult chooseAndImport(QWidget *parent, Source source);
bool confirmDelete(QWidget *parent, const QString &id);
void removePet(const QString &id);
} // namespace petlibrary
