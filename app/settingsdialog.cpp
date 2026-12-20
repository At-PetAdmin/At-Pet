#include "agentregistry.h"
#include "settingsdialog.h"
#include "chatsettings.h"
#include "settingstitlebar.h"
#include "petcatalog.h"
#include "petconfig.h"
#include "petwindow.h"
#include "quotepack.h"
#include "theme.h"
#include "agentsetup.h"
#include "tokensdialog.h"
#include "updateswidget.h"

#include <QApplication>
#include <QButtonGroup>
#include <QBoxLayout>
#include <QCheckBox>
#include <QComboBox>
#include <QDateTime>
#include <QDir>
#include <QDesktopServices>
#include <QDoubleSpinBox>
#include <QFile>
#include <QFileDialog>
#include <QFileInfo>
#include <QGraphicsEffect>
#include <QGridLayout>
#include <QGroupBox>
#include <QHBoxLayout>
#include <QHeaderView>
#include <QIcon>
#include <QImage>
#include <QImageReader>
#include <QPixmapCache>
#include <QJsonArray>
#include <QJsonDocument>
#include <QJsonObject>
#include <QLabel>
#include <QLineEdit>
#include <QListWidget>
#include <QMessageBox>
#include <QMouseEvent>
#include <QPainter>
#include <QPainterPath>
#include <QPlainTextEdit>
#include <QPushButton>
#include <QSaveFile>
#include <QScrollArea>
#include <QScreen>
#include <QSettings>
#include <QSet>
#include <QSharedPointer>
#include <QSignalBlocker>
#include <QSpinBox>
#include <QSlider>
#include <QSplitter>
#include <QStandardPaths>
#include <QTextBrowser>
#include <QTabWidget>
#include <QTabBar>
#include <QVariantAnimation>
#include <QTableWidget>
#include <QThread>
#include <QToolButton>
#include <QScrollBar>
#include <QDialogButtonBox>
#include <QVBoxLayout>
#include <QtMath>

namespace {
class LibraryComboBox final : public QComboBox {
public:
    using QComboBox::QComboBox;

protected:
    void paintEvent(QPaintEvent *event) override {
        QComboBox::paintEvent(event);
        QPainter painter(this);
        painter.setRenderHint(QPainter::Antialiasing);
        painter.setPen(QPen(palette().color(QPalette::ButtonText), 1.5, Qt::SolidLine, Qt::RoundCap, Qt::RoundJoin));
        painter.translate(width() - 16, height() / 2);
        const QPointF chevron[] = {{-4, -2}, {0, 2}, {4, -2}};
        painter.drawPolyline(chevron, 3);
    }
};

class PreviewResetButton final : public QToolButton {
public:
    explicit PreviewResetButton(QWidget *parent) : QToolButton(parent) {
        setFixedSize(30, 30);
        setCursor(Qt::PointingHandCursor);
        setFocusPolicy(Qt::StrongFocus);
    }

protected:
    void paintEvent(QPaintEvent *event) override {
        QToolButton::paintEvent(event);
        QPainter painter(this);
        painter.setRenderHint(QPainter::Antialiasing);
        painter.translate(width() / 2., height() / 2.);
        painter.setPen(QPen(palette().color(QPalette::ButtonText), 1.6, Qt::SolidLine, Qt::RoundCap, Qt::RoundJoin));
        painter.drawArc(QRectF(-6, -6, 12, 12), 150 * 16, -298 * 16);
        painter.drawPolyline(QPolygonF{{-5.5, -7}, {-5.5, -3}, {-1.5, -3}});
    }
};

class SettingsTabs final : public QTabWidget {
public:
    explicit SettingsTabs(QWidget *parent) : QTabWidget(parent) {
        tabBar()->setDrawBase(false);
        connect(this, &QTabWidget::currentChanged, this, [this] { updateGeometry(); });
    }

    QSize minimumSizeHint() const override {
        // A tall library or agent page must not push the chat save button off-screen.
        if (auto *chat = qobject_cast<ChatSettings *>(currentWidget())) {
            return chat->minimumSizeHint() + QSize(8, tabBar()->sizeHint().height() + 8);
        }
        return QTabWidget::minimumSizeHint();
    }
};

class BottomFadeEffect final : public QGraphicsEffect {
public:
    explicit BottomFadeEffect(QScrollArea *area, QObject *parent = nullptr)
        : QGraphicsEffect(parent), area_(area) {
        auto *bar = area_->verticalScrollBar();
        connect(bar, &QScrollBar::valueChanged, this, &BottomFadeEffect::syncViewport);
        connect(bar, &QScrollBar::rangeChanged, this, &BottomFadeEffect::syncViewport);
    }

protected:
    void draw(QPainter *painter) override {
        const auto *bar = area_->verticalScrollBar();
        const int remaining = bar ? qMax(0, bar->maximum() - bar->value()) : 0;
        const bool active = remaining > 0;
        wasActive_ = active;
        if (!active) {
            drawSource(painter);
            return;
        }
        QPoint offset;
        const QPixmap pixmap = sourcePixmap(Qt::LogicalCoordinates, &offset, QGraphicsEffect::NoPad);
        if (pixmap.isNull())
            return;
        QImage buffer = pixmap.toImage().convertToFormat(QImage::Format_ARGB32_Premultiplied);
        const qreal dpr = buffer.devicePixelRatio();
        const qreal bufW = buffer.width() / dpr;
        const qreal bufH = buffer.height() / dpr;
        const qreal viewH = area_->viewport()->height();
        const qreal fadeH = qMin<qreal>(44.0, qMin<qreal>(remaining * 1.5, viewH * 0.5));
        const qreal fadeEnd = viewH - offset.y();
        const qreal fadeStart = fadeEnd - fadeH;
        if (fadeStart < bufH && fadeH > 0.0) {
            QPainter bp(&buffer);
            bp.setCompositionMode(QPainter::CompositionMode_DestinationIn);
            QLinearGradient mask(0.0, fadeStart, 0.0, fadeEnd);
            mask.setColorAt(0.0, QColor(0, 0, 0, 255));
            mask.setColorAt(0.55, QColor(0, 0, 0, 140));
            mask.setColorAt(1.0, QColor(0, 0, 0, 0));
            bp.fillRect(QRectF(0.0, fadeStart, bufW, fadeH), mask);
            if (fadeEnd < bufH)
                bp.fillRect(QRectF(0.0, fadeEnd, bufW, bufH - fadeEnd), Qt::transparent);
        }
        painter->drawImage(offset, buffer);
    }

private:
    void syncViewport() {
        const auto *bar = area_->verticalScrollBar();
        const bool active = bar && bar->maximum() > bar->value();
        if (active || wasActive_) {
            area_->viewport()->update();
            wasActive_ = active;
        }
    }

    QScrollArea *area_;
    bool wasActive_ = false;
};

const QStringList builtinAnimations = {
    QStringLiteral("idle"), QStringLiteral("walk"), QStringLiteral("sleep"),
    QStringLiteral("thinking"), QStringLiteral("work"), QStringLiteral("review"),
    QStringLiteral("error"), QStringLiteral("done"), QStringLiteral("cancelled"),
    QStringLiteral("tool"), QStringLiteral("interact"), QStringLiteral("permission")
};

QString translatedAgentDescription(const AgentDefinition &agent) {
    const QByteArray source = agent.description.toUtf8();
    return QCoreApplication::translate("AgentRegistry", source.constData());
}

QString translatedAnimationName(const QString &name) {
    if (name == "idle") return QCoreApplication::translate("SettingsDialog", "Idle");
    if (name == "walk") return QCoreApplication::translate("SettingsDialog", "Walk");
    if (name == "sleep") return QCoreApplication::translate("SettingsDialog", "Sleep");
    if (name == "thinking") return QCoreApplication::translate("SettingsDialog", "Thinking");
    if (name == "work") return QCoreApplication::translate("SettingsDialog", "Working");
    if (name == "review") return QCoreApplication::translate("SettingsDialog", "Review");
    if (name == "error") return QCoreApplication::translate("SettingsDialog", "Error");
    if (name == "done") return QCoreApplication::translate("SettingsDialog", "Completed");
    if (name == "cancelled") return QCoreApplication::translate("SettingsDialog", "Cancelled");
    if (name == "tool") return QCoreApplication::translate("SettingsDialog", "Using tools");
    if (name == "interact") return QCoreApplication::translate("SettingsDialog", "Interact");
    if (name == "permission") return QCoreApplication::translate("SettingsDialog", "Permission");
    return name;
}

}

// ---------------- PetPreviewWidget ----------------

PetPreviewWidget::PetPreviewWidget(QWidget *parent) : QWidget(parent) {
    setMinimumSize(180, 148);
    setSizePolicy(QSizePolicy::Expanding, QSizePolicy::Expanding);

    timer_.setTimerType(Qt::PreciseTimer);
    connect(&timer_, &QTimer::timeout, this, &PetPreviewWidget::tick);
    timer_.start(125); // 8 fps default
}

void PetPreviewWidget::setPetDefinition(const QJsonObject &definition, const QString &spriteSheetPath) {
    definition_ = definition;
    spriteSheet_ = spriteSheetPath.isEmpty() ? QImage() : QImage(spriteSheetPath);
    const QSize frame = petconfig::frameSize(definition_).boundedTo({4096, 4096});
    frameWidth_ = frame.width();
    frameHeight_ = frame.height();
    scale_ = petconfig::scale(definition_);

    const QString defAnim = definition_.value("defaultAnimation").toString();
    const auto animations = availableAnimations();
    if (!defAnim.isEmpty() && animations.contains(defAnim)) {
        currentAnimation_ = defAnim;
    } else if (!animations.contains(currentAnimation_)) {
        currentAnimation_ = QStringLiteral("idle");
    }

    setAnimationFps(animationFps());
    frame_ = 0;
    updateFrames();
    update();
}

QStringList PetPreviewWidget::availableAnimations() const {
    QStringList list = builtinAnimations;
    for (const QString &key : definition_.value("animations").toObject().keys()) {
        if (!list.contains(key)) list.append(key);
    }
    return list;
}

void PetPreviewWidget::setAnimation(const QString &animName) {
    if (currentAnimation_ == animName) return;
    currentAnimation_ = animName;
    frame_ = 0;
    setAnimationFps(animationFps());
    updateFrames();
    update();
}

void PetPreviewWidget::setAnimationFps(int fps) {
    timer_.setInterval(qMax(30, 1000 / qBound(1, fps, 30)));
}

void PetPreviewWidget::setCheckerColors(const QColor &checkerA, const QColor &checkerB) {
    checkerA_ = checkerA;
    checkerB_ = checkerB;
    update();
}

int PetPreviewWidget::animationFps() const {
    return petconfig::defaultFps(definition_, currentAnimation_);
}

void PetPreviewWidget::updateFrames() {
    frames_.clear();
    const QJsonObject animations = definition_.value("animations").toObject();
    const QJsonObject animation = animations.value(currentAnimation_).toObject();
    if (animation.isEmpty() || spriteSheet_.isNull()) {
        return;
    }

    const QJsonValue configuredFrames = animation.value("frames");
    if (configuredFrames.isArray()) {
        for (const QJsonValue &value : configuredFrames.toArray()) {
            if (frames_.size() == 256) break;
            frames_.append(qMax(0, value.toInt()));
        }
    } else if (animation.contains("start") || animation.contains("end")) {
        const int first = qMax(0, animation.value("start").toInt(0));
        const int last = qMax(first, animation.value("end").toInt(first));
        for (int i = first; i <= last && i - first < 256; ++i)
            frames_.append(i);
    } else {
        const int row = qMax(0, animation.value("row").toInt(0));
        const int count = qBound(1, configuredFrames.toInt(1), 256);
        const int columns = qMax(1, spriteSheet_.width() / frameWidth_);
        for (int i = 0; i < count; ++i)
            frames_.append(row * columns + i);
    }
}

void PetPreviewWidget::tick() {
    ++frame_;
    update();
}

void PetPreviewWidget::paintEvent(QPaintEvent *) {
    QPainter painter(this);
    painter.setRenderHint(QPainter::Antialiasing);

    const int previewSize = qMin(width(), height()) - 16;
    const QRect previewBox((width() - previewSize) / 2, (height() - previewSize) / 2, previewSize, previewSize);
    painter.save();
    QPainterPath backdrop;
    backdrop.addRoundedRect(QRectF(rect()).adjusted(0, 0, 0, 8), 8, 8);
    painter.setClipPath(backdrop);
    painter.setOpacity(.6);
    constexpr int gridSize = 16;
    for (int y = 0; y < height(); y += gridSize) {
        for (int x = 0; x < width(); x += gridSize) {
            const bool odd = ((x / gridSize) + (y / gridSize)) % 2 == 1;
            painter.fillRect(QRect(x, y, gridSize, gridSize), odd ? checkerB_ : checkerA_);
        }
    }
    painter.restore();

    painter.save();
    painter.setClipRect(previewBox);
    if (!spriteSheet_.isNull() && !frames_.isEmpty()) {
        const int columns = qMax(1, spriteSheet_.width() / frameWidth_);
        const int frameIndex = frames_.at(frame_ % frames_.size());
        const QRect source((frameIndex % columns) * frameWidth_, (frameIndex / columns) * frameHeight_,
                           frameWidth_, frameHeight_);

        // Calculate aspect fit scaled size
        const qreal targetW = frameWidth_ * scale_;
        const qreal targetH = frameHeight_ * scale_;
        // Leave space for enlarging the pet without clipping the preview.
        const qreal fit = qMin(1.0, previewSize * 0.46 / qMax(targetW, targetH));
        const qreal renderW = targetW * fit * sizeFactor_;
        const qreal renderH = targetH * fit * sizeFactor_;

        const QRect targetRect(previewBox.center().x() - renderW / 2,
                               previewBox.center().y() - renderH / 2,
                               renderW, renderH);

        painter.drawImage(targetRect, spriteSheet_, source);
    } else {
        // Draw fallback vector pet in preview
        const qreal bob = currentAnimation_ == "sleep" ? 0.0 : qSin(frame_ * 0.18) * 3.0;
        const int w = qRound(qMin(previewSize * 0.4, 120.0) * sizeFactor_);
        const int h = w;
        QRectF body(previewBox.center().x() - w / 2, previewBox.center().y() - h / 2 + bob, w, h);

        QColor fur(247, 185, 111);
        if (currentAnimation_ == "error") fur = QColor(235, 117, 115);
        if (currentAnimation_ == "done") fur = QColor(128, 207, 158);
        if (currentAnimation_ == "thinking" || currentAnimation_ == "review") fur = QColor(145, 190, 231);
        if (currentAnimation_ == "tool" || currentAnimation_ == "work") fur = QColor(238, 202, 115);
        if (currentAnimation_ == "cancelled") fur = QColor(173, 164, 189);

        painter.setPen(QPen(QColor(79, 67, 61), 3));
        painter.setBrush(fur);
        QPainterPath ears;
        ears.moveTo(body.left() + 7, body.top() + 17);
        ears.lineTo(body.left() + 1, body.top() - 15);
        ears.lineTo(body.left() + 27, body.top() + 7);
        ears.moveTo(body.right() - 7, body.top() + 17);
        ears.lineTo(body.right() - 1, body.top() - 15);
        ears.lineTo(body.right() - 27, body.top() + 7);
        painter.drawPath(ears);
        painter.drawEllipse(body);

        const qreal eyeY = body.top() + body.height() * 0.42;
        painter.setPen(Qt::NoPen);
        painter.setBrush(QColor(52, 48, 50));
        if (currentAnimation_ != "sleep" && currentAnimation_ != "cancelled") {
            painter.drawEllipse(QPointF(body.left() + body.width() * 0.34, eyeY), 3.2, 4.2);
            painter.drawEllipse(QPointF(body.left() + body.width() * 0.66, eyeY), 3.2, 4.2);
        } else {
            painter.setPen(QPen(QColor(52, 48, 50), 2));
            painter.drawLine(QPointF(body.left() + body.width() * .27, eyeY), QPointF(body.left() + body.width() * .41, eyeY));
            painter.drawLine(QPointF(body.left() + body.width() * .59, eyeY), QPointF(body.left() + body.width() * .73, eyeY));
        }
        painter.setPen(QPen(QColor(52, 48, 50), 2));
        painter.drawArc(QRectF(body.center().x() - 5, eyeY + 8, 10, 7), 200 * 16, 140 * 16);
    }
    painter.restore();
}

// ---------------- SettingsDialog ----------------

SettingsDialog::SettingsDialog(QWidget *parent, std::function<agentdiscovery::Result()> scanAgents)
    : QDialog(parent), scanAgents_(std::move(scanAgents)) {
    setWindowFlags(windowFlags() | Qt::FramelessWindowHint | Qt::WindowMinMaxButtonsHint);
    setWindowTitle(tr("At-Pet Settings & Library"));
    setAttribute(Qt::WA_TranslucentBackground);
    resize(QSize(960, 896).boundedTo(screen()->availableGeometry().size() - QSize(48, 48)));
    setupUi();
    applyStyle();
    loadSettings();
    updateAgentSetupUi();
    filterAgents();
    updateAgentDiscoveryLabel();
    refreshPetsList();
    refreshQuotePackStatus();
    petList_->setFocus(Qt::OtherFocusReason);
}

void SettingsDialog::showEvent(QShowEvent *event) {
    QDialog::showEvent(event);
    nativeBackdrop_ = uitheme::applyBackdrop(this, material_, dark_);
}

void SettingsDialog::paintEvent(QPaintEvent *) {
    QPainter painter(this);
    painter.save();
    uitheme::paintBackdrop(painter, rect(), material_, dark_, nativeBackdrop_);
    painter.restore();
    if (material_ == uitheme::Material::Mica && !nativeBackdrop_) {
        const auto colors = property("micaTint").value<QImage>();
        if (!colors.isNull()) {
            painter.save();
            painter.setRenderHint(QPainter::SmoothPixmapTransform);
            painter.setOpacity(dark_ ? .10 : .14);
            painter.drawImage(rect(), colors);
            painter.restore();
        }
    }
    if (!isMaximized()) {
        painter.setPen(dark_ ? QColor(255,255,255,68) : QColor(50,72,110,65));
        const int radius = property("cornerRadius").toInt();
        if (radius > 0) {
            painter.setRenderHint(QPainter::Antialiasing);
            painter.drawRoundedRect(QRectF(rect()).adjusted(0.5, 0.5, -0.5, -0.5), radius, radius);
        } else {
            painter.drawRect(rect().adjusted(0,0,-1,-1));
        }
    }
}

void SettingsDialog::applyStyle() {
    const auto palette = uitheme::materialPalette(uitheme::resolvePalette(uitheme::modeFromSettings()), material_);
    dark_ = palette.dark;
    setProperty("aero", material_ == uitheme::Material::Frosted);
    if (isVisible())
        nativeBackdrop_ = uitheme::applyBackdrop(this, material_, dark_);
    update();
    const auto color = [](const QColor &c) { return c.name(QColor::HexRgb); };

    previewWidget_->setCheckerColors(palette.checkerA, palette.checkerB);
    setStyleSheet(uitheme::settingsDialogStyle(palette, material_));

    installedPetsLabel_->setStyleSheet(QStringLiteral("font-weight: 600; font-size: 14px; color: %1;").arg(color(palette.text)));
    previewLabel_->setStyleSheet(QStringLiteral("font-weight: 600; font-size: 14px; color: %1;").arg(color(palette.text)));
    importStatusLabel_->setStyleSheet(QStringLiteral("color: %1; font-size: 12px; padding: 2px 4px;").arg(color(palette.statusOk)));
    quotePackStatusLabel_->setStyleSheet(QStringLiteral("color: %1; font-size: 12px;").arg(color(palette.textSecondary)));
    agentHeaderLabel_->setStyleSheet(QStringLiteral("font-size: 13px; color: %1; margin-bottom: 8px;").arg(color(palette.textSecondary)));
    petInfoLabel_->setStyleSheet(QStringLiteral("background: %1; border: 1px solid %2; border-radius: 8px; padding: 10px; color: %3; font-size: 12px;")
                                     .arg(palette.previewCard.name(QColor::HexArgb), color(palette.border), color(palette.textSecondary)));
    for (QLabel *label : agentDescriptionLabels_)
        label->setStyleSheet(QStringLiteral("color: %1; font-size: 11px;").arg(color(palette.textFaint)));
    updateAgentConnectionLabels();
}

void SettingsDialog::setupUi() {
    auto *mainLayout = new QVBoxLayout(this);
    mainLayout->setContentsMargins(18, 9, 18, 14);
    mainLayout->setSpacing(12);
    titleBar_ = new SettingsTitleBar(this);
    mainLayout->addWidget(titleBar_);
    translateCaption();

    tabWidget_ = new SettingsTabs(this);
    auto *pages = new QScrollArea(this);
    pages->setCursor(Qt::ArrowCursor);
    pages->setWidgetResizable(true);
    pages->setWidget(tabWidget_);
    pages->setAutoFillBackground(false);
    pages->viewport()->setAutoFillBackground(false);
    mainLayout->addWidget(pages);

    // ---------------- TAB 1: Pet Library & Preview ----------------
    auto *petLibraryTab = new QWidget;
    auto *petLayout = new QGridLayout(petLibraryTab);
    petLayout->setContentsMargins(16, 16, 16, 16);
    petLayout->setHorizontalSpacing(20);
    petLayout->setVerticalSpacing(10);
    petLayout->setColumnStretch(0, 2);
    petLayout->setColumnStretch(1, 3);

    // Left column: Pet list and import actions
    auto *leftCol = new QVBoxLayout;
    leftCol->setSpacing(9);
    installedPetsLabel_ = new QLabel(tr("Installed Pets:"), petLibraryTab);
    petLayout->addWidget(installedPetsLabel_, 0, 0);

    petList_ = new QListWidget(petLibraryTab);
    petList_->setUniformItemSizes(true);
    petList_->setIconSize(QSize(42, 42));
    petList_->setSpacing(3);
    petList_->setToolTip(tr("Each entry shows the pet name and its library folder ID."));
    leftCol->addWidget(petList_);

    importStatusLabel_ = new QLabel(petLibraryTab);
    importStatusLabel_->setWordWrap(true);
    importStatusLabel_->hide();
    leftCol->addWidget(importStatusLabel_);

    auto *btnImportLayout = new QHBoxLayout;
    btnImportLayout->setSpacing(9);
    btnImportFiles_ = new QPushButton(tr("Import Config + Sheet…"), petLibraryTab);
    btnImportFolder_ = new QPushButton(tr("Import Folder…"), petLibraryTab);
    btnImportLayout->addWidget(btnImportFiles_);
    btnImportLayout->addWidget(btnImportFolder_);
    leftCol->addLayout(btnImportLayout);

    auto *btnActionLayout = new QHBoxLayout;
    btnActionLayout->setSpacing(9);
    btnDeletePet_ = new QPushButton(tr("Delete Pet"), petLibraryTab);
    btnDeletePet_->setObjectName("dangerBtn");
    btnEditPetJson_ = new QPushButton(tr("Edit pet.json…"), petLibraryTab);
    btnEditPetJson_->setToolTip(tr("Edit the selected pet's configuration; changes reload instantly."));
    btnActionLayout->addWidget(btnEditPetJson_);
    btnActionLayout->addWidget(btnDeletePet_);
    leftCol->addLayout(btnActionLayout);

    petLayout->addLayout(leftCol, 1, 0);

    // Right column: Live Preview, animation selector, details and apply
    auto *rightCol = new QVBoxLayout;
    rightCol->setSpacing(9);
    auto *previewHeader = new QHBoxLayout;
    previewLabel_ = new QLabel(petLibraryTab);
    animCombo_ = new LibraryComboBox(petLibraryTab);
    animCombo_->setObjectName("previewAnimation");
    animCombo_->setSizeAdjustPolicy(QComboBox::AdjustToMinimumContentsLengthWithIcon);
    animCombo_->setMinimumContentsLength(12);
    previewLabel_->setBuddy(animCombo_);
    previewHeader->addWidget(previewLabel_, 1);
    previewHeader->addWidget(animCombo_);
    petLayout->addLayout(previewHeader, 0, 1);

    auto *panel = new QFrame(petLibraryTab);
    panel->setObjectName("petPreviewPanel");
    auto *panelLayout = new QVBoxLayout(panel);
    panelLayout->setContentsMargins(0, 0, 0, 0);
    panelLayout->setSpacing(0);
    previewWidget_ = new PetPreviewWidget(panel);
    panelLayout->addWidget(previewWidget_, 1);
    rightCol->addWidget(panel, 1);

    auto *controls = new QGridLayout;
    controls->setContentsMargins(16, 10, 12, 10);
    controls->setHorizontalSpacing(12);
    controls->setVerticalSpacing(6);
    controls->setColumnStretch(1, 1);
    panelLayout->addLayout(controls);
    const auto addControl = [panel, controls](int row, QLabel *label, QSpinBox *value, QToolButton *reset) {
        auto *slider = new QSlider(Qt::Horizontal, panel);
        slider->setRange(value->minimum(), value->maximum());
        slider->setCursor(Qt::PointingHandCursor);
        label->setBuddy(slider);
        value->setButtonSymbols(QAbstractSpinBox::NoButtons);
        value->setAlignment(Qt::AlignCenter);
        value->setKeyboardTracking(false);
        controls->addWidget(label, row, 0);
        controls->addWidget(slider, row, 1);
        controls->addWidget(value, row, 2);
        controls->addWidget(reset, row, 3);
        connect(slider, &QSlider::valueChanged, value, &QSpinBox::setValue);
        connect(value, &QSpinBox::valueChanged, slider, &QSlider::setValue);
        return slider;
    };

    fpsLabel_ = new QLabel(panel);
    animFpsSpin_ = new QSpinBox(panel);
    animFpsSpin_->setObjectName("previewFps");
    animFpsSpin_->setRange(1, 30);
    resetFps_ = new PreviewResetButton(panel);
    resetFps_->setObjectName("resetPreviewFps");
    animFpsSlider_ = addControl(0, fpsLabel_, animFpsSpin_, resetFps_);
    animFpsSlider_->setObjectName("previewFpsSlider");
    animFpsSlider_->setPageStep(5);
    connect(resetFps_, &QToolButton::clicked, this, [this] {
        animFpsSpin_->setValue(previewWidget_->animationFps());
    });

    sizeLabel_ = new QLabel(panel);
    sizePercent_ = new QSpinBox(panel);
    sizePercent_->setObjectName("petSizePercent");
    sizePercent_->setRange(petconfig::minSizePercent, petconfig::maxSizePercent);
    sizePercent_->setSuffix("%");
    sizePercent_->setSingleStep(5);
    resetSize_ = new PreviewResetButton(panel);
    resetSize_->setObjectName("resetPetSize");
    auto *sizeSlider = addControl(1, sizeLabel_, sizePercent_, resetSize_);
    sizeSlider->setObjectName("petSizeSlider");
    resetSize_->setEnabled(false);
    connect(sizePercent_, &QSpinBox::valueChanged, this, [this](int percent) {
        resetSize_->setEnabled(percent != 100);
        const QString id = currentSelectedPetId();
        if (id.isEmpty()) return;
        previewWidget_->setSizePercent(percent);
        if (petconfig::sizePercent(id) == percent) return;
        QSettings().setValue(petconfig::sizeKey(id), percent);
        emit petSizeChanged(id);
    });
    connect(resetSize_, &QToolButton::clicked, this, [this] { sizePercent_->setValue(100); });

    petDetails_ = new QToolButton(petLibraryTab);
    petDetails_->setObjectName("petDetails");
    petDetails_->setToolButtonStyle(Qt::ToolButtonTextBesideIcon);
    petDetails_->setCheckable(true);
    petDetails_->setArrowType(Qt::RightArrow);
    petDetails_->setCursor(Qt::PointingHandCursor);
    rightCol->addWidget(petDetails_, 0, Qt::AlignLeft);
    petInfoLabel_ = new QLabel(petLibraryTab);
    petInfoLabel_->setWordWrap(true);
    petInfoLabel_->hide();
    rightCol->addWidget(petInfoLabel_);
    connect(petDetails_, &QToolButton::toggled, this, [this](bool expanded) {
        petDetails_->setArrowType(expanded ? Qt::DownArrow : Qt::RightArrow);
        petInfoLabel_->setVisible(expanded);
    });
    translatePreviewControls();

    petQuotePackGroupBox_ = new QGroupBox(tr("Pet Quotes"), petLibraryTab);
    auto *petQuoteLayout = new QVBoxLayout(petQuotePackGroupBox_);
    petQuotePackStatusLabel_ = new QLabel(petQuotePackGroupBox_);
    petQuotePackStatusLabel_->setObjectName(QStringLiteral("petQuotePackStatusLabel"));
    petQuotePackStatusLabel_->setWordWrap(true);
    petQuoteLayout->addWidget(petQuotePackStatusLabel_);
    auto *petQuoteActions = new QHBoxLayout;
    btnImportPetQuotePack_ = new QPushButton(tr("Import pet quotes…"), petQuotePackGroupBox_);
    btnImportPetQuotePack_->setObjectName(QStringLiteral("importPetQuotePackButton"));
    btnResetPetQuotePack_ = new QPushButton(tr("Use global quotes"), petQuotePackGroupBox_);
    btnResetPetQuotePack_->setObjectName(QStringLiteral("resetPetQuotePackButton"));
    petQuoteActions->addWidget(btnImportPetQuotePack_);
    petQuoteActions->addWidget(btnResetPetQuotePack_);
    petQuoteLayout->addLayout(petQuoteActions);
    rightCol->addWidget(petQuotePackGroupBox_);
    connect(btnImportPetQuotePack_, &QPushButton::clicked, this, &SettingsDialog::onImportPetQuotePack);
    connect(btnResetPetQuotePack_, &QPushButton::clicked, this, &SettingsDialog::onResetPetQuotePack);

    btnApplyPet_ = new QPushButton(tr("Set as Current Pet"), petLibraryTab);
    btnApplyPet_->setObjectName("primaryBtn");

    petLayout->addLayout(rightCol, 1, 1);
    personalityLabel_ = new QLabel(tr("Personality:"), petLibraryTab);
    auto *personalityRow = new QHBoxLayout;
    personalityRow->addWidget(personalityLabel_);
    personalityCombo_ = new LibraryComboBox(petLibraryTab);
    personalityCombo_->setObjectName("personalityCombo");
    personalityCombo_->addItem(tr("Balanced"), "balanced");
    personalityCombo_->addItem(tr("Lively"), "lively");
    personalityCombo_->addItem(tr("Quiet"), "quiet");
    personalityCombo_->addItem(tr("Focused"), "focused");
    personalityRow->addWidget(personalityCombo_, 1);
    rightCol->addLayout(personalityRow);
    rightCol->addWidget(btnApplyPet_);
    connect(personalityCombo_, QOverload<int>::of(&QComboBox::activated), this, [this] {
        const QString id = currentSelectedPetId();
        if (id.isEmpty()) return;
        QSettings().setValue("pets/personality/" + id, personalityCombo_->currentData());
        emit personalityChanged();
    });
    tabWidget_->addTab(petLibraryTab, tr("Pet Library & Preview"));

    // ---------------- TAB 2: Agent Monitoring Switches ----------------
    auto *agentsTab = new QWidget;
    auto *agentsLayout = new QVBoxLayout(agentsTab);
    agentsLayout->setContentsMargins(20, 20, 20, 20);
    agentsLayout->setSpacing(12);

    agentHeaderLabel_ = new QLabel(tr("Select the Agents whose events you want to show. Set up their hooks in one click, or follow the organization plugin guide. Connection status updates when real events arrive."), agentsTab);
    agentHeaderLabel_->setWordWrap(true);
    agentsLayout->addWidget(agentHeaderLabel_);

    auto *gatewayRow = new QHBoxLayout;
    agentGatewayCheck_ = new QCheckBox(tr("Enable unified Agent gateway"), agentsTab);
    agentGatewayCheck_->setObjectName("agentGatewayCheck");
    agentGatewayCheck_->setToolTip(tr("Receive Agent events, permission requests, and questions. Changes take effect immediately. Requests already received can still be answered."));
    connect(agentGatewayCheck_, &QCheckBox::clicked, this, [this](bool enabled) {
        QSettings().setValue(QStringLiteral("agents/gatewayEnabled"), enabled);
        emit agentGatewayToggled(enabled);
    });
    gatewayRow->addWidget(agentGatewayCheck_, 1);
    btnScanAgents_ = new QPushButton(tr("Detect local Agents"), agentsTab);
    btnScanAgents_->setObjectName("scanLocalAgents");
    btnScanAgents_->setToolTip(tr("Find Agents in this user's global tool installations."));
    connect(btnScanAgents_, &QPushButton::clicked, this, &SettingsDialog::scanLocalAgents);
    gatewayRow->addWidget(btnScanAgents_);
    btnTokensUsage_ = new QPushButton(tr("Tokens usage…"), agentsTab);
    btnTokensUsage_->setObjectName("openTokensUsage");
    connect(btnTokensUsage_, &QPushButton::clicked, this, [this] { TokensDialog(this).exec(); });
    gatewayRow->addWidget(btnTokensUsage_);
    agentsLayout->addLayout(gatewayRow);
    agentDiscoveryLabel_ = new QLabel(agentsTab);
    agentDiscoveryLabel_->setObjectName("agentDiscoveryStatus");
    agentDiscoveryLabel_->setWordWrap(true);
    agentsLayout->addWidget(agentDiscoveryLabel_);

    auto *agentToolbar = new QHBoxLayout;
    agentSearch_ = new QLineEdit(agentsTab);
    agentSearch_->setObjectName("agentSearch");
    agentSearch_->setClearButtonEnabled(true);
    agentToolbar->addWidget(agentSearch_, 1);
    agentSummary_ = new QLabel(agentsTab);
    agentToolbar->addWidget(agentSummary_);
    btnConfigureAgents_ = new QPushButton(agentsTab);
    btnConfigureAgents_->setObjectName("configureSelectedAgents");
    connect(btnConfigureAgents_, &QPushButton::clicked, this, [this] {
        QStringList keys;
        for (const auto &agent : agentDefinitions())
            if (agentDetected(agent.key) && agentCheckboxes_.value(agent.key)->isChecked()) keys << agent.key;
        configureAgents(keys);
    });
    agentToolbar->addWidget(btnConfigureAgents_);
    agentsLayout->addLayout(agentToolbar);

    auto *agentScrollArea = new QScrollArea(agentsTab);
    agentScrollArea->setWidgetResizable(true);
    agentScrollArea->setFrameShape(QFrame::NoFrame);
    agentScrollArea->setHorizontalScrollBarPolicy(Qt::ScrollBarAlwaysOff);
    agentScrollArea->viewport()->setAutoFillBackground(false);
    agentScrollArea->viewport()->setGraphicsEffect(new BottomFadeEffect(agentScrollArea, agentScrollArea->viewport()));
    connect(agentSearch_, &QLineEdit::textChanged, this, [this, agentScrollArea] {
        filterAgents();
        agentScrollArea->verticalScrollBar()->setValue(0);
    });
    agentGroupBox_ = new QGroupBox(tr("Agent connections"), agentScrollArea);
    agentGroupBox_->setObjectName(QStringLiteral("agentConnectionsGroup"));
    agentGroupBox_->setAutoFillBackground(false);
    auto *groupLayout = new QVBoxLayout(agentGroupBox_);
    groupLayout->setContentsMargins(0, 8, 4, 20);
    groupLayout->setSpacing(12);

    for (const AgentDefinition &agent : agentDefinitions()) {
        auto *itemWidget = new QFrame(agentGroupBox_);
        itemWidget->setProperty("agentCard", true);
        agentCards_.insert(agent.key, itemWidget);
        auto *itemLayout = new QVBoxLayout(itemWidget);
        itemLayout->setContentsMargins(14, 12, 14, 12);
        itemLayout->setSpacing(8);

        auto *chk = new QCheckBox(agent.displayName, itemWidget);
        chk->setChecked(true);
        chk->setObjectName("agentEnabled_" + agent.key);
        agentCheckboxes_.insert(agent.key, chk);
        connect(chk, &QCheckBox::toggled, this, &SettingsDialog::updateAgentSetupUi);

        auto *connectionLabel = new QLabel(itemWidget);
        connectionLabel->setObjectName(QStringLiteral("agentConnection_") + agent.key);
        connectionLabel->setTextFormat(Qt::PlainText);
        auto *nameLayout = new QHBoxLayout;
        nameLayout->addWidget(chk);
        nameLayout->addStretch();
        nameLayout->addWidget(connectionLabel);
        auto *binding = new QComboBox(itemWidget);
        binding->setObjectName(QStringLiteral("agentPet_") + agent.key);
        agentPetCombos_.insert(agent.key, binding);
        agentConnectionLabels_.insert(agent.key, connectionLabel);

        auto *descLabel = new QLabel(itemWidget);
        descLabel->setWordWrap(true);
        agentDescriptionLabels_.insert(agent.key, descLabel);

        itemLayout->addLayout(nameLayout);
        itemLayout->addWidget(descLabel);
        auto *actions = new QHBoxLayout;
        actions->addWidget(binding, 1);
        auto *guide = new QPushButton(itemWidget);
        guide->setObjectName("agentGuide_" + agent.key);
        agentGuideButtons_.insert(agent.key, guide);
        connect(guide, &QPushButton::clicked, this, [this, key = agent.key] { showAgentGuide(key); });
        actions->addWidget(guide);
        if (agentsetup::canConfigure(agent.key)) {
            auto *setup = new QPushButton(itemWidget);
            setup->setObjectName("agentSetup_" + agent.key);
            agentSetupButtons_.insert(agent.key, setup);
            connect(setup, &QPushButton::clicked, this, [this, key = agent.key] { configureAgents({key}); });
            actions->addWidget(setup);
        }
        itemLayout->addLayout(actions);
        groupLayout->addWidget(itemWidget);
    }
    agentSearchEmpty_ = new QLabel(agentGroupBox_);
    agentSearchEmpty_->setObjectName("agentSearchEmpty");
    agentSearchEmpty_->setWordWrap(true);
    groupLayout->addWidget(agentSearchEmpty_);
    updateAgentDescriptions();
    updateAgentConnectionLabels();
    groupLayout->addStretch(1);
    agentScrollArea->setWidget(agentGroupBox_);
    agentsLayout->addWidget(agentScrollArea, 1);
    agentSetupResult_ = new QLabel(agentsTab);
    agentSetupResult_->setObjectName("agentSetupResult");
    agentSetupResult_->setWordWrap(true);
    agentSetupResult_->setTextFormat(Qt::PlainText);
    agentSetupResult_->setTextInteractionFlags(Qt::TextSelectableByMouse);
    agentSetupResult_->hide();
    agentsLayout->addWidget(agentSetupResult_);
    updateAgentSetupUi();

    subagentPetCheck_ = new QCheckBox(tr("Show a separate pet for each subagent session reported by incoming events"), agentsTab);
    agentsLayout->addWidget(subagentPetCheck_);

    permissionForwardingCheck_ = new QCheckBox(tr("Allow permission requests to be forwarded to At-Pet"), agentsTab);
    permissionForwardingCheck_->setObjectName("permissionForwardingCheck");
    permissionForwardingCheck_->setToolTip(tr("When disabled, new requests stay with the Agent. Pending requests still need a decision."));
    agentsLayout->addWidget(permissionForwardingCheck_);
    btnSaveAgents_ = new QPushButton(tr("Save Event Filters"), agentsTab);
    btnSaveAgents_->setObjectName("primaryBtn");
    connect(btnSaveAgents_, &QPushButton::clicked, this, &SettingsDialog::saveSettings);
    agentsLayout->addWidget(btnSaveAgents_, 0, Qt::AlignRight);

    tabWidget_->addTab(agentsTab, tr("Agent Monitoring"));
    connect(tabWidget_, &QTabWidget::currentChanged, this, [this, agentsTab](int index) {
        if (tabWidget_->widget(index) == agentsTab && !agentsScanned_)
            scanLocalAgents();
    });

    // ---------------- TAB 3: General Settings ----------------
    auto *generalTab = new QWidget;
    auto *generalLayout = new QVBoxLayout(generalTab);
    generalLayout->setContentsMargins(20, 20, 20, 20);
    generalLayout->setSpacing(12);

    auto *uiGroup = new QGroupBox(tr("Preferences"), generalTab);
    auto *uiForm = new QGridLayout(uiGroup);
    uiForm->setSpacing(14);
    uiForm->setColumnStretch(1, 1);

    preferencesGroupBox_ = uiGroup;
    languageLabel_ = new QLabel(tr("Interface Language:"), uiGroup);
    uiForm->addWidget(languageLabel_, 0, 0);
    languageCombo_ = new QComboBox(uiGroup);
    languageCombo_->addItem(tr("Simplified Chinese"), "zh_CN");
    languageCombo_->addItem(tr("English"), "en");
    uiForm->addWidget(languageCombo_, 0, 1);

    themeLabel_ = new QLabel(tr("Interface Theme:"), uiGroup);
    uiForm->addWidget(themeLabel_, 1, 0);
    themeCombo_ = new QComboBox(uiGroup);
    themeCombo_->addItem(tr("Follow System"), QStringLiteral("system"));
    themeCombo_->addItem(tr("Light"), QStringLiteral("light"));
    themeCombo_->addItem(tr("Dark"), QStringLiteral("dark"));
    uiForm->addWidget(themeCombo_, 1, 1);

    materialLabel_ = new QLabel(uiGroup);
    uiForm->addWidget(materialLabel_, 2, 0);
    auto *materialRow = new QHBoxLayout;
    materialRow->setContentsMargins(0, 0, 0, 0);
    materialRow->setSpacing(6);
    materials_ = new QButtonGroup(this);
    const QStringList materialKeys{"solid", "frosted", "acrylic", "mica"};
    const QString savedMaterial = QSettings().value("ui/material").toString();
    const int selectedMaterial = materialKeys.contains(savedMaterial)
        ? materialKeys.indexOf(savedMaterial)
        : int(uitheme::Material::Frosted);
    for (int i = 0; i < materialKeys.size(); ++i) {
        auto *button = new QPushButton(uiGroup);
        button->setObjectName("material_" + materialKeys[i]);
        button->setProperty("materialChoice", true);
        button->setAutoDefault(false);
        button->setCheckable(true);
        button->setCursor(Qt::PointingHandCursor);
        materials_->addButton(button, i);
        materialRow->addWidget(button);
    }
    materialRow->addStretch(1);
    uiForm->addLayout(materialRow, 2, 1);
    material_ = uitheme::Material(selectedMaterial);
    materials_->button(selectedMaterial)->setChecked(true);
    translateMaterials();
    connect(materials_, &QButtonGroup::idClicked, this, [this, materialKeys](int index) {
        material_ = uitheme::Material(index);
        QSettings().setValue("ui/material", materialKeys[index]);
        applyStyle();
    });


    autoDndCheck_ = new QCheckBox(tr("Do not disturb automatically in full-screen apps (shrink to the screen edge)"), uiGroup);
    autoDndCheck_->setToolTip(tr("When a full-screen game or editor is in the foreground, the pet shrinks into a small\nbubble at the screen edge. Summon it again from the tray icon."));
    uiForm->addWidget(autoDndCheck_, 3, 0, 1, 2);

    gravityCheck_ = new QCheckBox(tr("Enable gravity (pet falls after being dragged)"), uiGroup);
    gravityCheck_->setObjectName(QStringLiteral("gravityCheck"));
    uiForm->addWidget(gravityCheck_, 4, 0, 1, 2);
    gravityScaleLabel_ = new QLabel(tr("Gravity strength:"), uiGroup);
    uiForm->addWidget(gravityScaleLabel_, 5, 0);
    gravityScaleSpin_ = new QDoubleSpinBox(uiGroup);
    gravityScaleSpin_->setRange(0.1, 3.0);
    gravityScaleSpin_->setSingleStep(0.1);
    gravityScaleSpin_->setDecimals(2);
    gravityScaleSpin_->setValue(1.0);
    gravityScaleSpin_->setToolTip(tr("1.00 is the default. Higher values make pets fall faster."));
    uiForm->addWidget(gravityScaleSpin_, 5, 1);
    completionSoundCheck_ = new QCheckBox(tr("Play a sound when an Agent task completes"), uiGroup);
    uiForm->addWidget(completionSoundCheck_, 6, 0, 1, 2);

    apiPortLabel_ = new QLabel(tr("Local API Port:"), uiGroup);
    uiForm->addWidget(apiPortLabel_, 7, 0);
    apiPortSpin_ = new QSpinBox(uiGroup);
    apiPortSpin_->setRange(1024, 65535);
    apiPortSpin_->setValue(8765);
    uiForm->addWidget(apiPortSpin_, 7, 1);

    generalLayout->addWidget(uiGroup);

    securityOptionsGroupBox_ = new QGroupBox(tr("Security Options"), generalTab);
    auto *securityOptionsLayout = new QVBoxLayout(securityOptionsGroupBox_);
    apiAuthenticationCheck_ = new QCheckBox(tr("Require a key for the local API"), securityOptionsGroupBox_);
    apiAuthenticationCheck_->setObjectName(QStringLiteral("apiAuthenticationCheck"));
    apiAuthenticationCheck_->setToolTip(tr("When disabled, any local process can use the API without a key. Changes take effect after restarting At-Pet."));
    securityOptionsLayout->addWidget(apiAuthenticationCheck_);
    generalLayout->addWidget(securityOptionsGroupBox_);

    quotePackGroupBox_ = new QGroupBox(tr("Quote Pack"), generalTab);
    auto *quotePackLayout = new QVBoxLayout(quotePackGroupBox_);
    quotePackLayout->setSpacing(8);
    quotePackDescriptionLabel_ = new QLabel(
        tr("Global quotes are used when a pet has no quotes for a category. Lines are picked by the interface language."),
        quotePackGroupBox_);
    quotePackDescriptionLabel_->setWordWrap(true);
    quotePackLayout->addWidget(quotePackDescriptionLabel_);
    auto *quotePackActions = new QHBoxLayout;
    btnImportQuotePack_ = new QPushButton(tr("Import quotes.json…"), quotePackGroupBox_);
    btnImportQuotePack_->setObjectName(QStringLiteral("importQuotePackButton"));
    connect(btnImportQuotePack_, &QPushButton::clicked, this, &SettingsDialog::onImportQuotePack);
    quotePackActions->addWidget(btnImportQuotePack_);
    quotePackActions->addStretch(1);
    quotePackLayout->addLayout(quotePackActions);
    quotePackStatusLabel_ = new QLabel(quotePackGroupBox_);
    quotePackStatusLabel_->setWordWrap(true);
    quotePackLayout->addWidget(quotePackStatusLabel_);
    generalLayout->addWidget(quotePackGroupBox_);

    generalLayout->addStretch(1);

    btnSaveGeneral_ = new QPushButton(tr("Apply General Settings"), generalTab);
    btnSaveGeneral_->setObjectName("primaryBtn");
    btnSaveGeneral_->setProperty("testId", QStringLiteral("saveGeneralButton"));
    connect(btnSaveGeneral_, &QPushButton::clicked, this, &SettingsDialog::onSaveGeneralSettings);
    generalLayout->addWidget(btnSaveGeneral_, 0, Qt::AlignRight);

    tabWidget_->addTab(generalTab, tr("General Settings"));

    auto *tasksTab = new QWidget;
    auto *tasksLayout = new QVBoxLayout(tasksTab);
    tasksNote_ = new QLabel(tr("Live sessions and the latest 50 results in this run. Waiting requests need your attention."));
    tasksNote_->setWordWrap(true);
    tasksLayout->addWidget(tasksNote_);
    tasksTable_ = new QTableWidget(0, 5, tasksTab);
    tasksTable_->setObjectName("tasksTable");
    tasksTable_->setHorizontalHeaderLabels({tr("Agent"), tr("Session"), tr("Status"), tr("Message"), tr("Updated")});
    tasksTable_->setEditTriggers(QAbstractItemView::NoEditTriggers);
    tasksTable_->setSelectionBehavior(QAbstractItemView::SelectRows);
    tasksTable_->horizontalHeader()->setSectionResizeMode(QHeaderView::ResizeToContents);
    tasksTable_->horizontalHeader()->setSectionResizeMode(3, QHeaderView::Stretch);
    tasksLayout->addWidget(tasksTable_);
    tabWidget_->addTab(tasksTab, tr("Tasks"));
    tabWidget_->addTab(new UpdatesWidget(tabWidget_), tr("Get updates"));
    chatSettings_ = new ChatSettings;
    tabWidget_->addTab(chatSettings_, tr("Pet Chat"));
    connect(chatSettings_, &ChatSettings::saved, this, &SettingsDialog::chatSettingsChanged);
    // Bottom close button
    auto *bottomLayout = new QHBoxLayout;
    bottomLayout->setSpacing(6);
    bottomLayout->addStretch(1);
    btnClose_ = new QPushButton(tr("Close"), this);
    connect(btnClose_, &QPushButton::clicked, this, &QDialog::accept);
    bottomLayout->addWidget(btnClose_);
    mainLayout->addLayout(bottomLayout);

    // Connections
    connect(petList_, &QListWidget::currentItemChanged, this, &SettingsDialog::onPetSelected);
    connect(btnImportFiles_, &QPushButton::clicked, this, [this] { importPet(petlibrary::Source::Files); });
    connect(btnImportFolder_, &QPushButton::clicked, this, [this] { importPet(petlibrary::Source::Folder); });
    connect(btnDeletePet_, &QPushButton::clicked, this, &SettingsDialog::onDeletePet);
    connect(btnEditPetJson_, &QPushButton::clicked, this, &SettingsDialog::onEditPetJson);
    connect(btnApplyPet_, &QPushButton::clicked, this, &SettingsDialog::onApplyAsActivePet);
    connect(animCombo_, QOverload<int>::of(&QComboBox::currentIndexChanged), this, [this](int index) {
        if (index >= 0)
            onAnimationSelectionChanged(animCombo_->itemData(index).toString());
    });
    connect(animFpsSpin_, QOverload<int>::of(&QSpinBox::valueChanged), this, &SettingsDialog::onAnimationFpsChanged);

}

void SettingsDialog::loadSettings() {
    QSettings settings;
    // Seeding widgets is not user intent. QCheckBox emits clicked()/toggled() for every
    // programmatic setChecked(), so each write below is muted with a QSignalBlocker: a stray
    // emission here would be read as "the user flipped this switch" by whoever listens.

    // Agent filters: default enabled
    for (auto it = agentCheckboxes_.begin(); it != agentCheckboxes_.end(); ++it) {
        const QString settingKey = QStringLiteral("agents/monitor_") + it.key();
        const QSignalBlocker blocker(it.value());
        it.value()->setChecked(settings.value(settingKey, true).toBool());
    }
    {
        const QSignalBlocker blocker(subagentPetCheck_);
        subagentPetCheck_->setChecked(settings.value("agents/showSubagentPets", false).toBool());
    }

    permissionForwardingCheck_->setChecked(settings.value("agents/allowPermissionForwarding", true).toBool());
    agentGatewayCheck_->setChecked(settings.value(QStringLiteral("agents/gatewayEnabled"), true).toBool());
    // General settings
    const QString lang = settings.value("ui/language", "zh_CN").toString();
    const int langIdx = languageCombo_->findData(lang);
    if (langIdx >= 0) languageCombo_->setCurrentIndex(langIdx);

    const QString theme = settings.value("ui/theme", QStringLiteral("system")).toString();
    const int themeIdx = themeCombo_->findData(theme);
    if (themeIdx >= 0) themeCombo_->setCurrentIndex(themeIdx);

    {
        const QSignalBlocker blocker(autoDndCheck_);
        autoDndCheck_->setChecked(settings.value("pet/autoDoNotDisturb", true).toBool());
    }
    {
        const QSignalBlocker blocker(gravityCheck_);
        gravityCheck_->setChecked(settings.value("pet/gravity", false).toBool());
    }
    {
        const QSignalBlocker blocker(gravityScaleSpin_);
        gravityScaleSpin_->setValue(settings.value("pet/gravityScale", 1.0).toDouble());
    }
    {
        const QSignalBlocker blocker(completionSoundCheck_);
        completionSoundCheck_->setChecked(settings.value("feedback/completionSound", true).toBool());
    }

    QString portText = QString::fromLocal8Bit(qgetenv("AT_PET_PORT"));
    quint16 defaultPort = 8765;
    if (!portText.isEmpty()) defaultPort = quint16(portText.toUInt());
    const QSignalBlocker portBlocker(apiPortSpin_);
    apiPortSpin_->setValue(settings.value("api/port", defaultPort).toUInt());
    apiAuthenticationCheck_->setChecked(settings.value("api/authenticationRequired", true).toBool());

    refreshQuotePackStatus();
}


void SettingsDialog::setGravityEnabled(bool enabled) {
    if (!gravityCheck_)
        return;
    // QSignalBlocker keeps this push from re-emitting toggled()/gravityToggled() and
    // bouncing the change straight back to the controller.
    const QSignalBlocker blocker(gravityCheck_);
    gravityCheck_->setChecked(enabled);
}

void SettingsDialog::setLanguage(const QString &language) {
    if (!languageCombo_)
        return;
    const int index = languageCombo_->findData(language);
    if (index < 0)
        return;
    // QSignalBlocker keeps this push from re-emitting currentIndexChanged()/languageChanged()
    // and bouncing the change straight back to the controller. retranslateUi() only rewrites
    // item text, so the controller re-pushes after QEvent::LanguageChange to realign the
    // selection; this slot must never read or write QSettings.
    const QSignalBlocker blocker(languageCombo_);
    languageCombo_->setCurrentIndex(index);
}

void SettingsDialog::refreshQuotePackStatus() {
    if (!quotePackStatusLabel_)
        return;
    const QString path = QuotePack::defaultPath();
    if (!QFileInfo::exists(path)) {
        quotePackStatusLabel_->setText(tr("No quote pack imported yet; each pet's own quotes are used."));
        return;
    }
    const QuotePack pack = QuotePack::load(path);
    if (pack.isEmpty()) {
        quotePackStatusLabel_->setText(tr("The installed quote pack has no usable quotes."));
        return;
    }
    quotePackStatusLabel_->setText(tr("Installed: %1 quotes across %2 languages.")
                                       .arg(pack.quoteCount())
                                       .arg(pack.languageCount()));
}

void SettingsDialog::onImportQuotePack() {
    const QString source = QFileDialog::getOpenFileName(
        this, tr("Import quote pack"), QString(),
        tr("JSON files (*.json);;All files (*)"));
    if (source.isEmpty())
        return;
    QString error;
    if (!QuotePack::install(source, &error)) {
        QMessageBox::warning(this, tr("Quote pack import failed"), error);
        return;
    }
    refreshQuotePackStatus();
    emit quotePackImported(QuotePack::defaultPath());
}

void SettingsDialog::refreshPetQuotePackStatus() {
    const QString id = currentSelectedPetId();
    btnImportPetQuotePack_->setEnabled(!id.isEmpty());
    const bool installed = !id.isEmpty() && QFileInfo::exists(QuotePack::petPath(id));
    btnResetPetQuotePack_->setEnabled(installed);
    const QuotePack pack = installed ? QuotePack::load(QuotePack::petPath(id)) : QuotePack();
    if (pack.isEmpty() && petcatalog::bundledIds().contains(id)) {
        const QuotePack bundled = QuotePack::load(QDir(petcatalog::directory(id)).filePath("quotes.json"));
        petQuotePackStatusLabel_->setText(tr("Built-in quotes: %1 lines across %2 languages. Custom pet and global quotes take priority.")
                                             .arg(bundled.quoteCount()).arg(bundled.languageCount()));
    } else if (pack.isEmpty()) {
        petQuotePackStatusLabel_->setText(tr("No usable pet quotes configured; global quotes are used."));
    } else {
        petQuotePackStatusLabel_->setText(tr("Pet quotes: %1 lines across %2 languages. Missing categories use global quotes.")
                                             .arg(pack.quoteCount()).arg(pack.languageCount()));
    }
}

void SettingsDialog::onImportPetQuotePack() {
    const QString id = currentSelectedPetId();
    if (id.isEmpty())
        return;
    const QString source = QFileDialog::getOpenFileName(
        this, tr("Import pet quotes"), QString(), tr("JSON files (*.json);;All files (*)"));
    if (source.isEmpty())
        return;
    QString error;
    if (!QuotePack::installForPet(source, id, &error)) {
        QMessageBox::warning(this, tr("Quote pack import failed"), error);
        return;
    }
    refreshPetQuotePackStatus();
}

void SettingsDialog::onResetPetQuotePack() {
    const QString id = currentSelectedPetId();
    if (id.isEmpty())
        return;
    QString error;
    if (!QuotePack::removeForPet(id, &error)) {
        QMessageBox::warning(this, tr("Could not reset pet quotes"), error);
        return;
    }
    refreshPetQuotePackStatus();
}

void SettingsDialog::saveSettings() {
    QSettings settings;
    for (auto it = agentCheckboxes_.begin(); it != agentCheckboxes_.end(); ++it) {
        const QString settingKey = QStringLiteral("agents/monitor_") + it.key();
        settings.setValue(settingKey, it.value()->isChecked());
    }
    settings.setValue("agents/showSubagentPets", subagentPetCheck_->isChecked());
    settings.setValue("agents/allowPermissionForwarding", permissionForwardingCheck_->isChecked());
    for (auto it = agentPetCombos_.cbegin(); it != agentPetCombos_.cend(); ++it)
        settings.setValue("agents/pet/" + it.key(), it.value()->currentData());
    settings.sync();
    emit agentFilterChanged();
    QMessageBox::information(this, tr("Settings Saved"), tr("Agent monitoring preferences have been updated."));
}

void SettingsDialog::onSaveGeneralSettings() {
    QSettings settings;
    const QString newLang = languageCombo_->currentData().toString();
    const bool autoDoNotDisturb = autoDndCheck_->isChecked();
    const bool gravity = gravityCheck_->isChecked();
    const qreal gravityScale = gravityScaleSpin_->value();
    const bool completionSound = completionSoundCheck_->isChecked();
    const quint16 apiPort = quint16(apiPortSpin_->value());
    const bool authenticationRequired = apiAuthenticationCheck_->isChecked();
    settings.setValue("ui/theme", themeCombo_->currentData().toString());
    // ui/language, pet/gravity, pet/gravityScale and feedback/completionSound
    // are persisted by the controller (the single source of truth) when it handles the signals
    // below; writing them here as well would desync the two the next time the dialog is
    // constructed.
    settings.setValue("pet/autoDoNotDisturb", autoDoNotDisturb);
    settings.setValue("api/port", apiPort);
    settings.setValue("api/authenticationRequired", authenticationRequired);

    emit languageChanged(newLang);
    emit autoDoNotDisturbToggled(autoDoNotDisturb);
    emit gravityToggled(gravity);
    emit gravityScaleChanged(gravityScale);
    emit completionSoundToggled(completionSound);
    emit localApiSettingsChanged(apiPort, authenticationRequired);

    applyStyle();

    QMessageBox::information(this, tr("Settings Applied"), tr("General settings have been applied."));
}

void SettingsDialog::refreshPetsList() {
    petList_->clear();
    refreshPetQuotePackStatus();

    QSettings settings;
    const QString currentSelected = settings.value("pet/selected").toString();
    QListWidgetItem *selectedItem = nullptr;
    for (const QString &id : petcatalog::ids()) {
        QString label;
        if (id == "default") {
            label = tr("At-Pet (Built-in Default)");
        } else if (petcatalog::isBuiltin(id)) {
            label = tr("%1 (Built-in)").arg(petcatalog::name(id));
        } else {
            QFile file(QDir(petcatalog::directory(id)).filePath("pet.json"));
            QString name;
            if (file.open(QIODevice::ReadOnly))
                name = QJsonDocument::fromJson(file.readAll()).object().value("name").toString();
            label = QStringLiteral("%1 (%2)").arg(name.isEmpty() ? id : name, id);
        }
        auto *item = new QListWidgetItem(label, petList_);
        if (petcatalog::isBuiltin(id)) {
            const QString path = ":/pets/" + id + "/";
            QPixmap portrait;
            if (!QPixmapCache::find(path, &portrait)) {
                QFile config(path + "pet.json");
                if (config.open(QIODevice::ReadOnly)) {
                    const auto def = QJsonDocument::fromJson(config.readAll()).object();
                    QImageReader reader(path + petconfig::spriteName(def));
                    reader.setClipRect(QRect(QPoint(), petconfig::frameSize(def)));
                    portrait = QPixmap::fromImage(reader.read().scaled(84, 84, Qt::KeepAspectRatio, Qt::SmoothTransformation));
                    QPixmapCache::insert(path, portrait);
                }
            }
            QIcon icon(portrait);
            icon.addPixmap(portrait, QIcon::Selected);
            item->setIcon(icon);
        }
        item->setData(Qt::UserRole, id);
        if (id == currentSelected || !selectedItem) selectedItem = item;
    }
    petList_->setCurrentItem(selectedItem);
    chatSettings_->refreshPets(petList_);
    for (auto it = agentPetCombos_.begin(); it != agentPetCombos_.end(); ++it) {
        QComboBox *combo = it.value();
        const QString saved = combo->count() ? combo->currentData().toString()
                                            : settings.value("agents/pet/" + it.key()).toString();
        const QSignalBlocker blocker(combo);
        combo->clear();
        combo->addItem(tr("Use current pet"), QString());
        for (int i = 0; i < petList_->count(); ++i) {
            auto *item = petList_->item(i);
            combo->addItem(item->text(), item->data(Qt::UserRole));
        }
        combo->setCurrentIndex(qMax(0, combo->findData(saved)));
    }
}

QString SettingsDialog::currentSelectedPetId() const {
    auto *item = petList_->currentItem();
    return item ? item->data(Qt::UserRole).toString() : QString();
}

void SettingsDialog::onPetSelected(QListWidgetItem *current, QListWidgetItem *) {
    refreshPetQuotePackStatus();
    if (!current) return;
    const QString id = current->data(Qt::UserRole).toString();
    sizePercent_->setValue(petconfig::sizePercent(id));
    const QSignalBlocker personalityBlocker(personalityCombo_);
    personalityCombo_->setCurrentIndex(qMax(0, personalityCombo_->findData(
        QSettings().value("pets/personality/" + id, "balanced").toString())));
    btnDeletePet_->setEnabled(!petcatalog::isBuiltin(id));
    btnEditPetJson_->setEnabled(!petcatalog::isBuiltin(id));
    const bool isDefault = id == "default" || id.isEmpty();
    const QString dir = isDefault ? PetWindow::builtinPetDirectory() : petcatalog::directory(id);
    QFile config(QDir(dir).filePath("pet.json"));
    QJsonDocument document;
    if (config.open(QIODevice::ReadOnly))
        document = QJsonDocument::fromJson(config.readAll());
    const auto def = PetWindow::withInferredAnimations(document.object());
    const QString sprite = petconfig::spriteName(def);
    const bool validSprite = !sprite.isEmpty() && (!isDefault || QFileInfo(sprite).fileName() == sprite);
    previewWidget_->setPetDefinition(def, validSprite ? QDir(dir).filePath(sprite) : QString());
    if (isDefault && def.isEmpty()) {
        QStringList localizedAnimations;
        for (const QString &animation : previewWidget_->availableAnimations())
            localizedAnimations.append(translatedAnimationName(animation));
        petInfoBaseText_ = tr("Name: Built-in At-Pet\nType: Dynamic vector rendering\nAnimations: %1")
                               .arg(localizedAnimations.join(QStringLiteral(", ")));
    } else if (document.isObject()) {
        const QSize frame = petconfig::frameSize(def);
        petInfoBaseText_ = tr("Name: %1\nID: %2\nSpritesheet: %3\nCell Size: %4x%5\nDefault FPS: %6")
                               .arg(def.value("name").toString(isDefault ? QStringLiteral("At-Pet") : id))
                               .arg(id).arg(sprite).arg(frame.width()).arg(frame.height())
                               .arg(def.value("fps").toInt(8));
    } else {
        petInfoBaseText_ = tr("Pet details are unavailable.");
    }

    // Populate animation combo
    animCombo_->blockSignals(true);
    animCombo_->clear();
    const QStringList anims = previewWidget_->availableAnimations();
    for (const QString &anim : anims)
        animCombo_->addItem(translatedAnimationName(anim), anim);
    const int selectedIndex = animCombo_->findData(previewWidget_->currentAnimation());
    if (selectedIndex >= 0)
        animCombo_->setCurrentIndex(selectedIndex);
    animCombo_->blockSignals(false);
    onAnimationSelectionChanged(animCombo_->currentData().toString());
}

void SettingsDialog::onAnimationSelectionChanged(const QString &animName) {
    if (animName.isEmpty()) return;
    previewWidget_->setAnimation(animName);
    const int fps = petconfig::savedFps(currentSelectedPetId(), animName, previewWidget_->animationFps());
    const QSignalBlocker blocker(animFpsSpin_);
    animFpsSpin_->setValue(fps);
    animFpsSlider_->setValue(fps);
    resetFps_->setEnabled(fps != previewWidget_->animationFps());
    previewWidget_->setAnimationFps(fps);
    updatePetInfoAnimationFps();
}

void SettingsDialog::onAnimationFpsChanged(int fps) {
    const QString petId = currentSelectedPetId();
    const QString animName = animCombo_->currentData().toString();
    if (petId.isEmpty() || animName.isEmpty()) return;
    QSettings settings;
    const QString key = petconfig::fpsKey(petId, animName);
    const bool customized = fps != previewWidget_->animationFps();
    if (customized)
        settings.setValue(key, fps);
    else
        settings.remove(key);
    resetFps_->setEnabled(customized);
    settings.sync();
    previewWidget_->setAnimationFps(fps);
    updatePetInfoAnimationFps();
    emit animationFpsChanged(petId, animName, fps);
}

void SettingsDialog::updatePetInfoAnimationFps() {
    if (!petInfoLabel_)
        return;
    if (petInfoBaseText_.isEmpty()) {
        petInfoLabel_->clear();
        return;
    }
    const QString animationKey = animCombo_->currentData().toString();
    if (animationKey.isEmpty()) {
        petInfoLabel_->setText(petInfoBaseText_);
        return;
    }
    petInfoLabel_->setText(petInfoBaseText_ + QLatin1Char('\n') + tr("Selected animation %1: %2 fps (used when this animation plays)")
        .arg(translatedAnimationName(animationKey))
        .arg(animFpsSpin_->value()));
}

void SettingsDialog::onApplyAsActivePet() {
    const QString id = currentSelectedPetId();
    if (id.isEmpty()) return;
    emit petSwitched(id);
    QMessageBox::information(this, tr("Pet Switched"), tr("Successfully switched to %1!").arg(petList_->currentItem()->text()));
}

void SettingsDialog::importPet(petlibrary::Source source) {
    const auto result = petlibrary::chooseAndImport(this, source);
    if (result.id.isEmpty()) return;
    emit petSwitched(result.id);
    refreshPetsList();
    importStatusLabel_->setText(tr("Imported and activated: %1").arg(result.name));
    importStatusLabel_->show();
    const QString message = source == petlibrary::Source::Folder
        ? tr("Pet folder '%1' was imported and is now the active desktop pet.")
        : tr("Pet '%1' was imported and is now the active desktop pet.");
    QMessageBox::information(this, tr("Import Successful"), message.arg(result.name));
}

void SettingsDialog::onDeletePet() {
    const QString id = currentSelectedPetId();
    if (!petlibrary::confirmDelete(this, id)) return;

    QSettings settings;
    if (settings.value("pet/selected").toString() == id) {
        emit petSwitched(QStringLiteral("default"));
    }
    petlibrary::removePet(id);
    refreshPetsList();
}

void SettingsDialog::onEditPetJson() {
    const QString id = currentSelectedPetId();
    if (petcatalog::isBuiltin(id) || !petid::isSafe(id)) return;
    const QString path = QDir(petcatalog::directory(id)).filePath("pet.json");
    QFile source(path);
    if (!source.open(QIODevice::ReadOnly)) {
        QMessageBox::warning(this, tr("Edit pet.json"),
            tr("Could not open %1 for editing.").arg(path));
        return;
    }
    QString text = QString::fromUtf8(source.readAll());
    source.close();
    if (text.startsWith(QChar(0xfeff))) text.remove(0, 1);

    QDialog dialog(this);
    dialog.setWindowTitle(tr("Edit %1").arg(path));
    auto *layout = new QVBoxLayout(&dialog);
    auto *hint = new QLabel(tr("Animations, sprite layout and random quotes (\"quotes\") are read from this file. "
                               "Saving reloads the pet instantly."), &dialog);
    hint->setWordWrap(true);
    layout->addWidget(hint);
    auto *editor = new QPlainTextEdit(text, &dialog);
    QFont mono(QStringLiteral("Consolas"));
    mono.setStyleHint(QFont::Monospace);
    editor->setFont(mono);
    dialog.resize(760, 560);
    layout->addWidget(editor, 1);
    auto *buttons = new QDialogButtonBox(QDialogButtonBox::Save | QDialogButtonBox::Cancel, &dialog);
    layout->addWidget(buttons);
    connect(buttons, &QDialogButtonBox::rejected, &dialog, &QDialog::reject);
    connect(buttons, &QDialogButtonBox::accepted, &dialog, [&dialog, editor] {
        QJsonParseError error;
        const QJsonDocument document = QJsonDocument::fromJson(editor->toPlainText().toUtf8(), &error);
        if (error.error != QJsonParseError::NoError || !document.isObject()) {
            const QString detail = error.error == QJsonParseError::NoError
                ? tr("The configuration must be a JSON object.")
                : tr("Invalid JSON at offset %1: %2").arg(error.offset).arg(error.errorString());
            QMessageBox::warning(&dialog, tr("Edit pet.json"), detail);
            return;
        }
        dialog.accept();
    });

    if (dialog.exec() != QDialog::Accepted) return;

    QSaveFile target(path);
    if (!target.open(QIODevice::WriteOnly) || target.write(editor->toPlainText().toUtf8()) < 0 || !target.commit()) {
        QMessageBox::warning(this, tr("Edit pet.json"),
            tr("Could not save %1.").arg(path));
        return;
    }
    QSettings().sync();
    importStatusLabel_->setText(tr("Saved %1. The pet reloads automatically.").arg(QFileInfo(path).fileName()));
    importStatusLabel_->show();
    onPetSelected(petList_->currentItem(), nullptr);
}

void SettingsDialog::setAgentConnections(const QJsonObject &connections) {
    agentConnections_ = connections;
    updateAgentConnectionLabels();
    updateAgentSetupUi();
}

void SettingsDialog::scanLocalAgents() {
    if (!btnScanAgents_->isEnabled())
        return;
    btnScanAgents_->setEnabled(false);
    updateAgentDiscoveryLabel();
    const auto detected = QSharedPointer<agentdiscovery::Result>::create();
    auto *scan = QThread::create([detected, scanAgents = scanAgents_] { *detected = scanAgents(); });
    connect(scan, &QThread::finished, this, [this, detected] {
        detectedAgents_ = detected->known;
        workBuddyEditions_ = detected->workBuddyEditions;
        setExternalAgentCards(*detected);
        agentsScanned_ = true;
        btnScanAgents_->setEnabled(true);
        updateAgentDiscoveryLabel();
        updateAgentSetupUi();
        filterAgents();
    });
    connect(scan, &QThread::finished, scan, &QObject::deleteLater);
    scan->start();
}

void SettingsDialog::setExternalAgentCards(const agentdiscovery::Result &agents) {
    for (auto it = externalAgentCards_.cbegin(); it != externalAgentCards_.cend(); ++it) {
        agentConnectionLabels_.remove(it.key());
        delete it.value();
    }
    externalAgentCards_.clear();
    externalAgentNames_ = agents.external;
    inaccessibleDesktopAgents_ = agents.inaccessibleDesktop;
    auto *layout = static_cast<QVBoxLayout *>(agentGroupBox_->layout());
    for (auto it = externalAgentNames_.cbegin(); it != externalAgentNames_.cend(); ++it) {
        auto *card = new QFrame(agentGroupBox_);
        card->setObjectName(QStringLiteral("externalAgent_") + it.key());
        card->setProperty("agentCard", true);
        auto *body = new QVBoxLayout(card);
        body->setContentsMargins(14, 12, 14, 12);
        auto *row = new QHBoxLayout;
        auto *name = new QLabel(it.value(), card);
        name->setTextFormat(Qt::PlainText);
        name->setWordWrap(true);
        auto *status = new QLabel(card);
        status->setTextFormat(Qt::PlainText);
        row->addWidget(name, 1);
        row->addWidget(status);
        body->addLayout(row);
        auto *description = new QLabel(externalAgentDescription(it.key()), card);
        description->setObjectName("externalAgentDescription");
        body->addWidget(description);
        agentConnectionLabels_.insert(it.key(), status);
        externalAgentCards_.insert(it.key(), card);
        layout->insertWidget(layout->count() - 1, card);
    }
    updateAgentConnectionLabels();
}

QString SettingsDialog::externalAgentDescription(const QString &key) const {
    return inaccessibleDesktopAgents_.contains(key) ? tr("Desktop shortcut found · Cannot read target")
                                                     : tr("External sender required");
}

void SettingsDialog::updateAgentDiscoveryLabel() {
    if (!btnScanAgents_->isEnabled()) {
        agentDiscoveryLabel_->show();
        agentDiscoveryLabel_->setText(tr("Detecting local Agents…"));
        return;
    }
    agentDiscoveryLabel_->setVisible(agentsScanned_ && detectedAgents_.isEmpty() && externalAgentNames_.isEmpty());
    agentDiscoveryLabel_->setText(tr("No globally installed Agents detected for this user."));
}

void SettingsDialog::updateAgentConnectionLabels() {
    const uitheme::Palette palette = uitheme::materialPalette(uitheme::resolvePalette(uitheme::modeFromSettings()), material_);
    for (auto it = agentConnectionLabels_.cbegin(); it != agentConnectionLabels_.cend(); ++it) {
        const QJsonObject connection = agentConnections_.value(it.key()).toObject();
        const QString status = connection.value("status").toString();
        QString text = tr("Not connected");
        QColor color = palette.textSecondary;
        if (status == "connected") {
            text = tr("Connected");
            color = palette.statusOk;
        } else if (status == "disconnected") {
            text = tr("Disconnected");
            color = palette.statusError;
        } else if (status == "inactive") {
            text = tr("No recent events");
            color = palette.statusWarn;
        }
        it.value()->setText(QStringLiteral("● ") + text);
        it.value()->setStyleSheet(QStringLiteral("color: %1; font-size: 11px;").arg(color.name()));
        QString tooltip = tr("Connectivity is based on incoming events, independently of the event filter. After 30 minutes without events, the status changes to No recent events.");
        const QDateTime lastSeen = QDateTime::fromString(connection.value("lastSeen").toString(), Qt::ISODateWithMs);
        if (lastSeen.isValid())
            tooltip += QLatin1Char('\n') + tr("Last event: %1").arg(lastSeen.toLocalTime().toString(QStringLiteral("yyyy-MM-dd HH:mm:ss")));
        it.value()->setToolTip(tooltip);
    }
}

void SettingsDialog::updateAgentDescriptions() {
    for (auto it = externalAgentCards_.cbegin(); it != externalAgentCards_.cend(); ++it)
        it.value()->findChild<QLabel *>("externalAgentDescription")->setText(externalAgentDescription(it.key()));
    for (const AgentDefinition &agent : agentDefinitions()) {
        QLabel *label = agentDescriptionLabels_.value(agent.key, nullptr);
        if (label) {
            label->setText(agent.key == "xiaomimimoagent"
                ? tr("Launcher available · Reports batch start and result")
                : agentsetup::canConfigure(agent.key)
                ? tr("One-click setup available · Backups preserve existing configuration")
                : agent.integration == AgentIntegration::ExternalRequired
                    ? tr("External integration required · See compatibility guide")
                    : tr("Plugin / manual setup · See the organization installation guide"));
            label->setToolTip(translatedAgentDescription(agent));
        }
    }
}

void SettingsDialog::updateAgentSetupUi() {
    int selected = 0, connected = 0;
    for (auto it = agentCheckboxes_.cbegin(); it != agentCheckboxes_.cend(); ++it) {
        if (!agentDetected(it.key())) continue;
        if (it.value()->isChecked()) ++selected;
        if (agentConnections_.value(it.key()).toObject().value("connected").toBool()) ++connected;
    }
    for (auto it = externalAgentNames_.cbegin(); it != externalAgentNames_.cend(); ++it)
        if (agentConnections_.value(it.key()).toObject().value("connected").toBool()) ++connected;
    agentSummary_->setText(tr("%1 selected · %2 connected").arg(selected).arg(connected));
    agentSearch_->setPlaceholderText(tr("Search Agents…"));
    btnConfigureAgents_->setText(tr("Set up selected Agents"));
    btnConfigureAgents_->setEnabled(selected > 0);
    btnConfigureAgents_->setToolTip(tr("Configure supported hooks for all checked Agents, including those hidden by search. Other Agents show installation guides."));
    for (auto it = agentSetupButtons_.cbegin(); it != agentSetupButtons_.cend(); ++it)
        it.value()->setText(it.key() == "xiaomimimoagent" ? tr("Install launcher") : tr("Set up hooks"));
    for (auto it = agentGuideButtons_.cbegin(); it != agentGuideButtons_.cend(); ++it) {
        const auto *agent = agentDefinitionFor(it.key());
        it.value()->setText(agent && agent->integration == AgentIntegration::ExternalRequired
            ? tr("Compatibility guide") : tr("Installation guide"));
    }
}

void SettingsDialog::filterAgents() {
    const QString query = agentSearch_->text().trimmed();
    const QString token = agentAppToken(query);
    const QString international = tr("International");
    const QString china = tr("China");
    QStringList traeEditions;
    if (detectedAgents_.contains("trae")) traeEditions.append(international);
    if (detectedAgents_.contains("traecn")) traeEditions.append(china);
    bool hasMatch = false;
    for (const auto &agent : agentDefinitions()) {
        QString edition;
        QString name = agent.displayName;
        if (agent.key == "trae") {
            edition = traeEditions.join(tr(", "));
        } else if (agent.key == "qoder" || agent.key == "qodercn") {
            name = QStringLiteral("Qoder");
            edition = agent.key == "qoder" ? international : china;
        } else if (agent.key == "workbuddy" && workBuddyEditions_.contains("workbuddyai")) {
            name = workBuddyEditions_.contains("workbuddy") ? QStringLiteral("WorkBuddy / WorkBuddy AI")
                                                           : QStringLiteral("WorkBuddy AI");
        }
        if (!edition.isEmpty()) name = tr("%1 (%2)").arg(name, edition);
        agentCheckboxes_.value(agent.key)->setText(name);
        const QString haystack = name + ' ' + agent.displayName;
        const bool matching = agentDetected(agent.key) &&
            (haystack.contains(query, Qt::CaseInsensitive) ||
             (!token.isEmpty() && (agent.key.contains(token) || agent.aliases.join(' ').contains(token))));
        agentCards_.value(agent.key)->setVisible(matching);
        hasMatch |= matching;
    }
    for (auto it = externalAgentCards_.cbegin(); it != externalAgentCards_.cend(); ++it) {
        const QString name = externalAgentNames_.value(it.key());
        const bool matching = name.contains(query, Qt::CaseInsensitive) || it.key().contains(query, Qt::CaseInsensitive);
        it.value()->setVisible(matching);
        hasMatch |= matching;
    }
    agentSearchEmpty_->setText(tr("No Agents match your search."));
    agentSearchEmpty_->setVisible(agentsScanned_ && !query.isEmpty() && !hasMatch);
}

bool SettingsDialog::agentDetected(const QString &key) const {
    return detectedAgents_.contains(key) || (key == "trae" && detectedAgents_.contains("traecn"));
}

void SettingsDialog::showAgentGuide(const QString &key) {
    const auto *agent = agentDefinitionFor(key);
    if (!agent) return;
    QDialog dialog(this);
    dialog.setWindowTitle(tr("%1 installation guide").arg(agent->displayName));
    dialog.resize(660, 440);
    auto *layout = new QVBoxLayout(&dialog);
    auto *text = new QTextBrowser(&dialog);
    text->setPlainText(agentsetup::guideText(key));
    layout->addWidget(text);
    auto *buttons = new QDialogButtonBox(QDialogButtonBox::Close, &dialog);
    auto *open = buttons->addButton(tr("Open organization repository"), QDialogButtonBox::ActionRole);
    connect(open, &QPushButton::clicked, &dialog, [&dialog, key] {
        if (!QDesktopServices::openUrl(agentsetup::guideUrl(key)))
            QMessageBox::warning(&dialog, tr("Installation guide"), tr("Could not open the browser."));
    });
    connect(buttons, &QDialogButtonBox::rejected, &dialog, &QDialog::reject);
    layout->addWidget(buttons);
    dialog.exec();
}

void SettingsDialog::configureAgents(const QStringList &keys) {
    if (keys.isEmpty()) return;
    QStringList details, manual;
    int configured = 0, failed = 0;
    const QString runtime = QDir(QStandardPaths::writableLocation(QStandardPaths::AppLocalDataLocation)).filePath("integrations");
    bool portOk = false;
    const uint overridePort = qEnvironmentVariable("AT_PET_PORT").toUInt(&portOk);
    const quint16 port = portOk && overridePort > 0 && overridePort <= 65535
        ? quint16(overridePort) : quint16(QSettings().value("api/port", 8765).toUInt());
    const bool hasNode = !QStandardPaths::findExecutable("node").isEmpty();
    for (const QString &key : keys) {
        const auto *agent = agentDefinitionFor(key);
        if (!agent) continue;
        if (!agentsetup::canConfigure(key)) {
            manual << agent->displayName;
            details << agent->displayName + "\n" + agentsetup::guideUrl(key).toString();
            continue;
        }
        if (!hasNode && key != "opencode") {
            ++failed;
            details << agent->displayName + ": " + tr("Install Node.js 20+ and restart At-Pet, then try again.");
            continue;
        }
        const auto result = agentsetup::configure(key, QDir::homePath(), runtime, port);
        if (!result.ok) {
            ++failed; details << agent->displayName + ": " + result.error; continue;
        }
        ++configured;
        details << agent->displayName + "\n" + result.path;
        if (!result.backup.isEmpty()) details << tr("Backup: %1").arg(result.backup);
    }
    const QString summary = tr("%1 configured · %2 need a guide · %3 failed").arg(configured).arg(manual.size()).arg(failed);
    agentSetupResult_->setText(summary);
    agentSetupResult_->show();
    QMessageBox box(failed ? QMessageBox::Warning : QMessageBox::Information, tr("Agent setup"), summary, QMessageBox::Ok, this);
    QString message = tr("Restart configured Agents and review their hooks. Connection status changes only after a real event. If the API port was changed, restart At-Pet too. Do not enable both direct hooks and a plugin for the same Agent.");
    if (!manual.isEmpty()) message += "\n\n" + tr("Open Installation guide on these Agent cards: %1").arg(manual.join(", "));
    box.setInformativeText(message);
    box.setDetailedText(details.join("\n\n"));
    box.exec();
}

void SettingsDialog::translateMaterials() {
    materialLabel_->setText(tr("Material"));
    const QStringList names{tr("Solid"), tr("Frosted Glass"), tr("Acrylic"), tr("Mica")};
    for (int i = 0; i < names.size(); ++i)
        materials_->button(i)->setText(names[i]);
}

void SettingsDialog::translatePreviewControls() {
    previewLabel_->setText(tr("Animation preview"));
    fpsLabel_->setText(tr("Frame rate"));
    sizeLabel_->setText(tr("Pet size"));
    animFpsSpin_->setSuffix(tr(" fps"));
    animFpsSpin_->setAccessibleName(fpsLabel_->text());
    sizePercent_->setAccessibleName(sizeLabel_->text());
    const auto fpsNote = tr("The matching live animation updates immediately; other animations use this rate when they next play.");
    animFpsSlider_->setToolTip(fpsNote);
    animFpsSpin_->setToolTip(fpsNote);
    resetFps_->setToolTip(tr("Restore the default frame rate for this animation"));
    resetSize_->setToolTip(tr("Reset size"));
    resetFps_->setAccessibleName(resetFps_->toolTip());
    resetSize_->setAccessibleName(resetSize_->toolTip());
    petDetails_->setText(tr("Pet details"));
}

void SettingsDialog::retranslateUi() {
    translateMaterials();
    setWindowTitle(tr("At-Pet Settings & Library"));
    tabWidget_->setTabText(3, tr("Tasks"));
    tasksNote_->setText(tr("Live sessions and the latest 50 results in this run. Waiting requests need your attention."));
    tasksTable_->setHorizontalHeaderLabels({tr("Agent"), tr("Session"), tr("Status"), tr("Message"), tr("Updated")});
    permissionForwardingCheck_->setText(tr("Allow permission requests to be forwarded to At-Pet"));
    personalityLabel_->setText(tr("Personality:"));
    const QStringList personalities{tr("Balanced"), tr("Lively"), tr("Quiet"), tr("Focused")};
    for (int i = 0; i < personalities.size(); ++i) personalityCombo_->setItemText(i, personalities[i]);
    tabWidget_->setTabText(0, tr("Pet Library & Preview"));
    tabWidget_->setTabText(1, tr("Agent Monitoring"));
    tabWidget_->setTabText(2, tr("General Settings"));

    installedPetsLabel_->setText(tr("Installed Pets:"));
    petList_->setToolTip(tr("Each entry shows the pet name and its library folder ID."));
    btnImportFiles_->setText(tr("Import Config + Sheet…"));
    btnImportFolder_->setText(tr("Import Folder…"));
    btnDeletePet_->setText(tr("Delete Pet"));
    btnEditPetJson_->setText(tr("Edit pet.json…"));
    btnEditPetJson_->setToolTip(tr("Edit the selected pet's configuration; changes reload instantly."));
    translatePreviewControls();
    btnApplyPet_->setText(tr("Set as Current Pet"));
    petQuotePackGroupBox_->setTitle(tr("Pet Quotes"));
    btnImportPetQuotePack_->setText(tr("Import pet quotes…"));
    btnResetPetQuotePack_->setText(tr("Use global quotes"));
    refreshPetQuotePackStatus();

    for (int i = 0; i < animCombo_->count(); ++i)
        animCombo_->setItemText(i, translatedAnimationName(animCombo_->itemData(i).toString()));

    agentHeaderLabel_->setText(tr("Select the Agents whose events you want to show. Set up their hooks in one click, or follow the organization plugin guide. Connection status updates when real events arrive."));
    agentGatewayCheck_->setText(tr("Enable unified Agent gateway"));
    agentGatewayCheck_->setToolTip(tr("Receive Agent events, permission requests, and questions. Changes take effect immediately. Requests already received can still be answered."));
    btnScanAgents_->setText(tr("Detect local Agents"));
    btnScanAgents_->setToolTip(tr("Find Agents in this user's global tool installations."));
    btnTokensUsage_->setText(tr("Tokens usage…"));
    updateAgentDiscoveryLabel();
    filterAgents();
    agentGroupBox_->setTitle(tr("Agent connections"));
    tabWidget_->setTabText(4, tr("Get updates"));
    tabWidget_->setTabText(tabWidget_->indexOf(chatSettings_), tr("Pet Chat"));
    updateAgentSetupUi();
    updateAgentConnectionLabels();
    subagentPetCheck_->setText(tr("Show a separate pet for each subagent session reported by incoming events"));
    btnSaveAgents_->setText(tr("Save Event Filters"));

    preferencesGroupBox_->setTitle(tr("Preferences"));
    languageLabel_->setText(tr("Interface Language:"));
    // Text only: the selection is owned by PetController, which pushes the authoritative
    // language with setLanguage() right after installing/removing the translator.
    languageCombo_->setItemText(0, tr("Simplified Chinese"));
    languageCombo_->setItemText(1, tr("English"));
    themeLabel_->setText(tr("Interface Theme:"));
    themeCombo_->setItemText(0, tr("Follow System"));
    themeCombo_->setItemText(1, tr("Light"));
    themeCombo_->setItemText(2, tr("Dark"));
    autoDndCheck_->setText(tr("Do not disturb automatically in full-screen apps (shrink to the screen edge)"));
    autoDndCheck_->setToolTip(tr("When a full-screen game or editor is in the foreground, the pet shrinks into a small\nbubble at the screen edge. Summon it again from the tray icon."));
    gravityScaleLabel_->setText(tr("Gravity strength:"));
    gravityScaleSpin_->setToolTip(tr("1.00 is the default. Higher values make pets fall faster."));
    apiPortLabel_->setText(tr("Local API Port:"));
    securityOptionsGroupBox_->setTitle(tr("Security Options"));
    apiAuthenticationCheck_->setText(tr("Require a key for the local API"));
    apiAuthenticationCheck_->setToolTip(tr("When disabled, any local process can use the API without a key. Changes take effect after restarting At-Pet."));
    quotePackGroupBox_->setTitle(tr("Quote Pack"));
    quotePackDescriptionLabel_->setText(tr("Global quotes are used when a pet has no quotes for a category. Lines are picked by the interface language."));
    btnImportQuotePack_->setText(tr("Import quotes.json…"));
    btnSaveGeneral_->setText(tr("Apply General Settings"));
    btnClose_->setText(tr("Close"));

    updateAgentDescriptions();
    refreshPetsList();
}

void SettingsDialog::translateCaption() {
    titleBar_->minimize->setCaption(tr("Minimize"));
    titleBar_->maximize->setCaption(isMaximized() ? tr("Restore") : tr("Maximize"));
    titleBar_->closeButton->setCaption(tr("Close"));
}

void SettingsDialog::changeEvent(QEvent *event) {
    if (titleBar_ && (event->type() == QEvent::LanguageChange || event->type() == QEvent::WindowStateChange))
        translateCaption();
    if (event->type() == QEvent::LanguageChange)
        retranslateUi();
    QDialog::changeEvent(event);
}

void SettingsDialog::showTasks() { tabWidget_->setCurrentIndex(3); }

void SettingsDialog::showChatSettings(const QString &petId) {
    chatSettings_->selectPet(petId);
    tabWidget_->setCurrentWidget(chatSettings_);
}

void SettingsDialog::setTasks(const QJsonObject &state) {
    const int scroll = tasksTable_->verticalScrollBar()->value();
    QJsonArray rows = state.value("pendingRequests").toArray();
    QSet<QString> waitingSessions;
    const auto keyFor = [](const QJsonObject &row) {
        return agentAppKey(normalizeAgentApp(row.value("agentApp").toString())) + QChar(0x1f) + row.value("sessionId").toString();
    };
    for (const auto &row : rows)
        if (!row.toObject().value("sessionId").toString().isEmpty()) waitingSessions.insert(keyFor(row.toObject()));
    for (const auto &row : state.value("sessions").toArray()) {
        const QString status = row.toObject().value("animation").toString();
        if (status != "done" && status != "error" && status != "cancelled" && !waitingSessions.contains(keyFor(row.toObject()))) rows.append(row);
    }
    for (const auto &row : state.value("recentResults").toArray()) rows.append(row);
    tasksTable_->setRowCount(rows.size());
    int index = 0;
    for (const auto &value : rows) {
        const auto row = value.toObject();
        const QString status = row.value("animation").toString();
        const QHash<QString, QString> labels{{"thinking", tr("Thinking")}, {"tool", tr("Using tools")},
            {"work", tr("Working")}, {"review", tr("Review")}, {"done", tr("Completed")},
            {"error", tr("Error")}, {"cancelled", tr("Cancelled")}, {"permission", tr("Waiting for permission")},
            {"question", tr("Waiting for answer")}};
        const QStringList cells{row.value("agentApp").toString(), row.value("sessionId").toString(),
            labels.value(status, status), row.value("message").toString(),
            QDateTime::fromString(row.value("updatedAt").toString(), Qt::ISODate).toLocalTime().toString("MM-dd HH:mm:ss")};
        for (int col = 0; col < cells.size(); ++col) {
            auto *item = new QTableWidgetItem(cells[col]);
            item->setToolTip(cells[col]);
            tasksTable_->setItem(index, col, item);
        }
        ++index;
    }
    tasksTable_->verticalScrollBar()->setValue(scroll);
}
