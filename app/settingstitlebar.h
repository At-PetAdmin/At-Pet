#pragma once

#include <QAbstractButton>
#include <QHBoxLayout>
#include <QLabel>
#include <QMouseEvent>
#include <QPainter>
#include <QPainterPath>
#include <QWindow>

// Keep caption controls separate from the dialog's default/Enter buttons.
class CaptionButton final : public QAbstractButton {
public:
    enum Action { Minimize, Maximize, Close };

    CaptionButton(Action action, QWidget *parent) : QAbstractButton(parent), action_(action) {
        setFixedSize(38, 30);
        setFocusPolicy(Qt::TabFocus);
        setAttribute(Qt::WA_Hover);
    }

    void setCaption(const QString &caption) {
        setAccessibleName(caption);
        setToolTip(caption);
        update();
    }

protected:
    void paintEvent(QPaintEvent *) override {
        QPainter p(this);
        p.setRenderHint(QPainter::Antialiasing);
        const bool active = underMouse() || isDown();
        QColor ink = palette().color(QPalette::WindowText);
        QColor fill = ink;
        fill.setAlpha(isDown() ? 55 : active ? 32 : 13);
        if (active && action_ == Close) {
            fill = isDown() ? QColor("#af2338") : QColor("#d93850");
            ink = Qt::white;
        }
        p.setPen(hasFocus() ? QPen(ink, 1) : QPen(Qt::NoPen));
        p.setBrush(fill);
        if (window()->property("aero").toBool()) {
            const bool close = action_ == Close;
            QLinearGradient glass(0, 0, 0, height());
            glass.setColorAt(0, close ? QColor("#ffb6a4") : QColor("#d3efff"));
            glass.setColorAt(.48, close ? QColor("#ee755d") : QColor("#92c9ea"));
            glass.setColorAt(.51, close ? QColor("#ba321b") : QColor("#4c93bd"));
            glass.setColorAt(1, close ? QColor("#e96543") : QColor("#9edaff"));
            p.setBrush(glass);
            p.setPen(QPen(active || hasFocus() ? Qt::white : QColor("#537595"), 1));
            p.drawRoundedRect(rect().adjusted(0,2,-1,-3), 5, 5);
            if (active) {
                p.setPen(Qt::NoPen);
                p.setBrush(QColor(255,255,255,isDown() ? 22 : 65));
                p.drawRoundedRect(rect().adjusted(1,3,-2,-4), 4, 4);
            }
            ink = close ? Qt::white : QColor("#143d57");
        } else {
            const int radius = window()->property("liquid").toBool() ? 14 : 5;
            p.drawRoundedRect(rect().adjusted(1,1,-1,-1), radius, radius);
        }
        p.translate(width()/2., height()/2.);
        p.setPen(QPen(ink, 1.4, Qt::SolidLine, Qt::RoundCap, Qt::RoundJoin));
        p.setBrush(Qt::NoBrush);
        if (action_ == Minimize) {
            p.drawLine(-5, 0, 5, 0);
        } else if (action_ == Close) {
            p.drawLine(-5,-5,5,5);
            p.drawLine(-5,5,5,-5);
        } else if (window()->isMaximized()) {
            p.drawRoundedRect(QRectF(-5,-3,8,8), 1.5, 1.5);
            p.drawPolyline(QPolygonF{{-3,-5},{5,-5},{5,3}});
        } else {
            p.drawRoundedRect(QRectF(-5,-5,10,10), 2, 2);
        }
    }

private:
    Action action_;
};

class SettingsTitleBar final : public QWidget {
public:
    explicit SettingsTitleBar(QWidget *dialog) : QWidget(dialog) {
        setObjectName("settingsTitleBar");
        setCursor(Qt::ArrowCursor);
        auto *row = new QHBoxLayout(this);
        row->setContentsMargins(0, 0, 0, 0);
        row->setSpacing(4);
        auto *logo = new QLabel(this);
        QPixmap badge(72,72);
        badge.fill(Qt::transparent);
        QPainter painter(&badge);
        painter.setRenderHints(QPainter::Antialiasing | QPainter::SmoothPixmapTransform);
        QPainterPath clip;
        clip.addRoundedRect(0,0,72,72,21,21);
        painter.setClipPath(clip);
        painter.drawPixmap(badge.rect(), QPixmap(":/branding/logo.png"));
        painter.end();
        badge.setDevicePixelRatio(3);
        logo->setPixmap(badge);
        logo->setAttribute(Qt::WA_TransparentForMouseEvents);
        row->addWidget(logo);
        row->addSpacing(4);
        auto *title = new QLabel(dialog->windowTitle(), this);
        title->setObjectName("settingsCaption");
        title->setAttribute(Qt::WA_TransparentForMouseEvents);
        connect(dialog, &QWidget::windowTitleChanged, title, &QLabel::setText);
        row->addWidget(title, 1);
        minimize = new CaptionButton(CaptionButton::Minimize, this);
        maximize = new CaptionButton(CaptionButton::Maximize, this);
        closeButton = new CaptionButton(CaptionButton::Close, this);
        minimize->setObjectName("captionMinimize");
        maximize->setObjectName("captionMaximize");
        closeButton->setObjectName("captionClose");
        row->addWidget(minimize);
        row->addWidget(maximize);
        row->addWidget(closeButton);
        connect(minimize, &QAbstractButton::clicked, dialog, &QWidget::showMinimized);
        connect(maximize, &QAbstractButton::clicked, this, &SettingsTitleBar::toggleMaximized);
        connect(closeButton, &QAbstractButton::clicked, dialog, &QWidget::close);
        dialog->setMouseTracking(true);
        dialog->installEventFilter(this);
    }

    CaptionButton *minimize;
    CaptionButton *maximize;
    CaptionButton *closeButton;

protected:
    void mousePressEvent(QMouseEvent *event) override {
        if (event->button() == Qt::LeftButton)
            window()->windowHandle()->startSystemMove();
    }

    void mouseDoubleClickEvent(QMouseEvent *event) override {
        if (event->button() == Qt::LeftButton)
            toggleMaximized();
    }

    bool eventFilter(QObject *object, QEvent *event) override {
        if (event->type() != QEvent::MouseMove && event->type() != QEvent::MouseButtonPress)
            return false;
        auto *dialog = static_cast<QWidget *>(object);
        auto *mouse = static_cast<QMouseEvent *>(event);
        const QPoint pos = mouse->position().toPoint();
        Qt::Edges edges;
        if (!dialog->isMaximized()) {
            if (pos.x() < 7) edges |= Qt::LeftEdge;
            if (pos.x() >= dialog->width()-7) edges |= Qt::RightEdge;
            if (pos.y() < 7) edges |= Qt::TopEdge;
            if (pos.y() >= dialog->height()-7) edges |= Qt::BottomEdge;
        }
        if (!edges) {
            dialog->unsetCursor();
            return false;
        }
        if (mouse->button() == Qt::LeftButton)
            return dialog->windowHandle()->startSystemResize(edges);
        const bool horizontal = edges & (Qt::LeftEdge | Qt::RightEdge);
        const bool vertical = edges & (Qt::TopEdge | Qt::BottomEdge);
        if (horizontal && vertical)
            dialog->setCursor(edges.testFlag(Qt::LeftEdge) == edges.testFlag(Qt::TopEdge)
                              ? Qt::SizeFDiagCursor : Qt::SizeBDiagCursor);
        else
            dialog->setCursor(horizontal ? Qt::SizeHorCursor : Qt::SizeVerCursor);
        return false;
    }

private:
    void toggleMaximized() {
        if (window()->isMaximized()) window()->showNormal();
        else window()->showMaximized();
    }
};
