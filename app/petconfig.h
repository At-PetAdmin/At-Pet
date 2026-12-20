#pragma once

#include <QJsonArray>
#include <QJsonObject>
#include <QSettings>
#include <QSize>
#include <QUrl>

namespace petconfig {

inline QString spriteName(const QJsonObject &definition) {
    const QString name = definition.value("sprite").toString();
    return name.isEmpty() ? definition.value("spriteSheet").toString() : name;
}

// Import validates explicitly supplied dimensions, with cell taking precedence.
// Display uses cell only to fill missing dimensions and supports legacy defaults.
inline QSize cellSize(const QJsonObject &definition, QSize fallback) {
    const QJsonValue cell = definition.value("cell");
    if (cell.isArray() && cell.toArray().size() >= 2) {
        const auto values = cell.toArray();
        return {values.at(0).toInt(fallback.width()), values.at(1).toInt(fallback.height())};
    }
    const auto object = cell.toObject();
    return {object.value("width").toInt(fallback.width()), object.value("height").toInt(fallback.height())};
}

inline QSize importSize(const QJsonObject &definition) {
    return cellSize(definition, {definition.value("frameWidth").toInt(), definition.value("frameHeight").toInt()});
}

inline QSize frameSize(const QJsonObject &definition) {
    const QSize cell = cellSize(definition, {128, 128});
    auto dimension = [](int value, int fallback) {
        return value > 0 ? value : (fallback > 0 ? fallback : 128);
    };
    return {dimension(definition.value("frameWidth").toInt(), cell.width()),
            dimension(definition.value("frameHeight").toInt(), cell.height())};
}

inline qreal scale(const QJsonObject &definition) {
    const double fallback = definition.contains("cell") ? 1.0 : 4.0;
    return qBound(0.25, definition.value("scale").toDouble(fallback), 8.0);
}

inline constexpr int minSizePercent = 50;
inline constexpr int maxSizePercent = 200;

inline QString sizeKey(const QString &petId) {
    return "pets/sizePercent/" + QString::fromLatin1(QUrl::toPercentEncoding(petId));
}

inline int sizePercent(const QString &petId) {
    return qBound(minSizePercent, QSettings().value(sizeKey(petId), 100).toInt(), maxSizePercent);
}

inline QString fpsKey(const QString &petId, const QString &animation) {
    return QStringLiteral("animationFps/%1/%2")
        .arg(QString::fromLatin1(QUrl::toPercentEncoding(petId)),
             QString::fromLatin1(QUrl::toPercentEncoding(animation)));
}

inline int defaultFps(const QJsonObject &definition, const QString &name) {
    const auto animation = definition.value("animations").toObject().value(name).toObject();
    return qBound(1, animation.value("fps").toInt(definition.value("fps").toInt(8)), 30);
}

inline int savedFps(const QString &petId, const QString &name, int fallback) {
    return qBound(1, QSettings().value(fpsKey(petId, name), fallback).toInt(), 30);
}

} // namespace petconfig
