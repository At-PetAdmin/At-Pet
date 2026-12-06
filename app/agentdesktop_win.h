#pragma once

#include <QString>
#include <QStringList>
#include <QVector>

namespace agentdesktop {
struct ShortcutTarget {
    QString executable;
    QString product;
    QString package;
    bool accessDenied = false;
};

QStringList folders();
QVector<ShortcutTarget> targets(const QStringList &directories);
}
