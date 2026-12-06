#pragma once

#include <QMap>
#include <QProcessEnvironment>
#include <QSet>
#include <QString>
#include <QStringList>

namespace agentdiscovery {
struct Result {
    QSet<QString> known;
    QMap<QString, QString> external;
    QSet<QString> inaccessibleDesktop;
    QSet<QString> workBuddyEditions;
};

Result scan();
Result scanUserInstallations(const QString &home, const QProcessEnvironment &environment);
#ifdef Q_OS_WIN
void addDesktopShortcuts(const QStringList &directories, Result &result);
#endif
}
