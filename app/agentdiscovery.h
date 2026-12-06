#pragma once

#include <QMap>
#include <QProcessEnvironment>
#include <QSet>
#include <QString>

namespace agentdiscovery {
struct Result {
    QSet<QString> known;
    QMap<QString, QString> external;
};

Result scan();
Result scanUserInstallations(const QString &home, const QProcessEnvironment &environment);
}
