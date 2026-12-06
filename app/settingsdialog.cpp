#include "agentregistry.h"
#include "settingsdialog.h"
#include "petcatalog.h"
#include "petwindow.h"
#include "quotepack.h"
#include "theme.h"
#include "agentsetup.h"
#include "tokensdialog.h"
#include "updateswidget.h"

#include <QApplication>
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
#include <QGridLayout>
#include <QGroupBox>
#include <QHBoxLayout>
#include <QHeaderView>
#include <QIcon>
#include <QImage>
#include <QJsonArray>
#include <QJsonDocument>
#include <QJsonObject>
#include <QLabel>
#include <QLineEdit>
#include <QListWidget>
#include <QMessageBox>
#include <QPainter>
#include <QPainterPath>
#include <QPlainTextEdit>
#include <QPushButton>
#include <QRegularExpression>
#include <QSaveFile>
#include <QScrollArea>
#include <QSettings>
#include <QSet>
#include <QSharedPointer>
#include <QSignalBlocker>
#include <QSpinBox>
#include <QSplitter>
#include <QStandardPaths>
#include <QTextBrowser>
#include <QTabWidget>
#include <QTableWidget>
#include <QThread>
#include <QScrollBar>
#include <QDialogButtonBox>
#include <QVBoxLayout>
#include <QUrl>
#include <QtMath>

namespace {
QString petLibraryPath() {
    return QDir(QStandardPaths::writableLocation(QStandardPaths::AppDataLocation)).filePath("pets");
}


QString animationFpsKey(const QString &petId, const QString &animation) {
    return QStringLiteral("animationFps/%1/%2")
        .arg(QString::fromLatin1(QUrl::toPercentEncoding(petId)),
             QString::fromLatin1(QUrl::toPercentEncoding(animation)));
}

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

bool copyDirRecursive(const QString &sourcePath, const QString &destinationPath) {
    QDir source(sourcePath);
    if (!source.exists() || !QDir().mkpath(destinationPath))
        return false;
    const QFileInfoList entries = source.entryInfoList(
        QDir::AllEntries | QDir::NoDotAndDotDot | QDir::Hidden | QDir::System,
        QDir::Name | QDir::DirsFirst);
    for (const QFileInfo &entry : entries) {
        if (entry.isSymLink()) continue;
        const QString destination = QDir(destinationPath).filePath(entry.fileName());
        if (entry.isDir()) {
            if (!copyDirRecursive(entry.absoluteFilePath(), destination))
                return false;
        } else if (!QFile::copy(entry.absoluteFilePath(), destination)) {
            return false;
        }
    }
    return true;
}
}

// ---------------- PetPreviewWidget ----------------

PetPreviewWidget::PetPreviewWidget(QWidget *parent) : QWidget(parent) {
    setMinimumSize(220, 220);
    setSizePolicy(QSizePolicy::Expanding, QSizePolicy::Expanding);

    timer_.setTimerType(Qt::PreciseTimer);
    connect(&timer_, &QTimer::timeout, this, &PetPreviewWidget::tick);
    timer_.start(125); // 8 fps default
}

void PetPreviewWidget::setPetDefinition(const QJsonObject &definition, const QString &spriteSheetPath) {
    definition_ = definition;
    spriteSheetPath_ = spriteSheetPath;
    if (!spriteSheetPath_.isEmpty() && QFile::exists(spriteSheetPath_)) {
        spriteSheet_ = QImage(spriteSheetPath_);
    } else {
        spriteSheet_ = QImage();
    }

    const QJsonValue cell = definition_.value("cell");
    int configuredWidth = definition_.value("frameWidth").toInt();
    int configuredHeight = definition_.value("frameHeight").toInt();
    if (cell.isArray() && cell.toArray().size() >= 2) {
        if (configuredWidth <= 0) configuredWidth = cell.toArray().at(0).toInt(128);
        if (configuredHeight <= 0) configuredHeight = cell.toArray().at(1).toInt(128);
    } else if (cell.isObject()) {
        const QJsonObject cellObject = cell.toObject();
        if (configuredWidth <= 0) configuredWidth = cellObject.value("width").toInt(128);
        if (configuredHeight <= 0) configuredHeight = cellObject.value("height").toInt(128);
    }
    frameWidth_ = qBound(1, configuredWidth > 0 ? configuredWidth : 128, 4096);
    frameHeight_ = qBound(1, configuredHeight > 0 ? configuredHeight : 128, 4096);
    fps_ = qBound(1, definition_.value("fps").toInt(8), 30);
    const double defaultScale = cell.isUndefined() ? 4.0 : 1.0;
    scale_ = qBound(0.25, definition_.value("scale").toDouble(defaultScale), 8.0);

    const QString defAnim = definition_.value("defaultAnimation").toString();
    if (!defAnim.isEmpty() && availableAnimations().contains(defAnim)) {
        currentAnimation_ = defAnim;
    } else if (!availableAnimations().contains(currentAnimation_)) {
        currentAnimation_ = QStringLiteral("idle");
    }

    const QJsonObject animation = definition_.value("animations").toObject().value(currentAnimation_).toObject();
    const int animationFps = qBound(1, animation.value("fps").toInt(fps_), 30);
    timer_.setInterval(qMax(30, 1000 / animationFps));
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
    const QJsonObject animation = definition_.value("animations").toObject().value(animName).toObject();
    const int fps = qBound(1, animation.value("fps").toInt(definition_.value("fps").toInt(8)), 30);
    timer_.setInterval(qMax(30, 1000 / fps));
    updateFrames();
    update();
}

void PetPreviewWidget::setAnimationFps(int fps) {
    timer_.setInterval(qMax(30, 1000 / qBound(1, fps, 30)));
}

void PetPreviewWidget::setChrome(const QColor &cardBackground, const QColor &cardBorder,
                                 const QColor &checkerA, const QColor &checkerB) {
    cardColor_ = cardBackground;
    cardBorderColor_ = cardBorder;
    checkerA_ = checkerA;
    checkerB_ = checkerB;
    update();
}

int PetPreviewWidget::animationFps() const {
    const QJsonObject animation = definition_.value("animations").toObject().value(currentAnimation_).toObject();
    return qBound(1, animation.value("fps").toInt(definition_.value("fps").toInt(8)), 30);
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

    // Draw checkered transparency background on the themed preview card
    painter.fillRect(rect(), cardColor_);
    painter.setPen(QPen(cardBorderColor_, 1));
    painter.drawRoundedRect(rect().adjusted(1, 1, -1, -1), 8, 8);

    // Checker pattern in the center
    const int previewSize = qMin(width() - 32, height() - 32);
    const QRect previewBox((width() - previewSize) / 2, (height() - previewSize) / 2, previewSize, previewSize);
    painter.save();
    painter.setClipRect(previewBox);

    const int gridSize = 16;
    for (int y = previewBox.top(); y < previewBox.bottom(); y += gridSize) {
        for (int x = previewBox.left(); x < previewBox.right(); x += gridSize) {
            bool odd = ((x / gridSize) + (y / gridSize)) % 2 == 1;
            painter.fillRect(QRect(x, y, gridSize, gridSize), odd ? checkerB_ : checkerA_);
        }
    }

    if (!spriteSheet_.isNull() && !frames_.isEmpty()) {
        const int columns = qMax(1, spriteSheet_.width() / frameWidth_);
        const int frameIndex = frames_.at(frame_ % frames_.size());
        const QRect source((frameIndex % columns) * frameWidth_, (frameIndex / columns) * frameHeight_,
                           frameWidth_, frameHeight_);

        // Calculate aspect fit scaled size
        const qreal targetW = frameWidth_ * scale_;
        const qreal targetH = frameHeight_ * scale_;
        qreal renderW = targetW;
        qreal renderH = targetH;
        if (renderW > previewBox.width() * 0.9 || renderH > previewBox.height() * 0.9) {
            const qreal factor = qMin((previewBox.width() * 0.9) / renderW, (previewBox.height() * 0.9) / renderH);
            renderW *= factor;
            renderH *= factor;
        }

        const QRect targetRect(previewBox.center().x() - renderW / 2,
                               previewBox.center().y() - renderH / 2,
                               renderW, renderH);

        painter.drawImage(targetRect, spriteSheet_, source);
    } else {
        // Draw fallback vector pet in preview
        const qreal bob = currentAnimation_ == "sleep" ? 0.0 : qSin(frame_ * 0.18) * 3.0;
        const int w = qMin(previewBox.width() * 0.6, 120.0);
        const int h = qMin(previewBox.height() * 0.6, 120.0);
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
    setWindowFlag(Qt::WindowMinimizeButtonHint, true);
    setWindowTitle(tr("At-Pet Settings & Library"));
    resize(900, 720);
    setupUi();
    applyStyle();
    loadSettings();
    updateAgentSetupUi();
    filterAgents();
    updateAgentDiscoveryLabel();
    refreshPetsList();
    refreshQuotePackStatus();
}

void SettingsDialog::applyStyle() {
    const uitheme::Palette palette = uitheme::resolvePalette(uitheme::modeFromSettings());
    const auto color = [](const QColor &c) { return c.name(QColor::HexRgb); };

    previewWidget_->setChrome(palette.previewCard, palette.previewCardBorder, palette.checkerA, palette.checkerB);
    setStyleSheet(uitheme::settingsDialogStyle(palette));

    installedPetsLabel_->setStyleSheet(QStringLiteral("font-weight: 600; font-size: 14px; color: %1;").arg(color(palette.text)));
    previewLabel_->setStyleSheet(QStringLiteral("font-weight: 600; font-size: 14px; color: %1;").arg(color(palette.text)));
    importStatusLabel_->setStyleSheet(QStringLiteral("color: %1; font-size: 12px; padding: 2px 4px;").arg(color(palette.statusOk)));
    quotePackStatusLabel_->setStyleSheet(QStringLiteral("color: %1; font-size: 12px;").arg(color(palette.textSecondary)));
    animationFpsNoteLabel_->setStyleSheet(QStringLiteral("color: %1; font-size: 11px;").arg(color(palette.textFaint)));
    agentHeaderLabel_->setStyleSheet(QStringLiteral("font-size: 13px; color: %1; margin-bottom: 8px;").arg(color(palette.textSecondary)));
    petInfoLabel_->setStyleSheet(QStringLiteral("background: %1; border: 1px solid %2; border-radius: 8px; padding: 10px; color: %3; font-size: 12px;")
                                     .arg(color(palette.surfaceAlt), color(palette.border), color(palette.textSecondary)));
    for (QLabel *label : agentDescriptionLabels_)
        label->setStyleSheet(QStringLiteral("color: %1; font-size: 11px;").arg(color(palette.textFaint)));
    updateAgentConnectionLabels();
}

void SettingsDialog::setupUi() {
    auto *mainLayout = new QVBoxLayout(this);
    mainLayout->setContentsMargins(18, 18, 18, 18);
    mainLayout->setSpacing(12);

    tabWidget_ = new QTabWidget(this);
    mainLayout->addWidget(tabWidget_);

    // ---------------- TAB 1: Pet Library & Preview ----------------
    auto *petLibraryTab = new QWidget;
    auto *petLayout = new QHBoxLayout(petLibraryTab);
    petLayout->setContentsMargins(16, 16, 16, 16);
    petLayout->setSpacing(20);

    // Left column: Pet list and import actions
    auto *leftCol = new QVBoxLayout;
    installedPetsLabel_ = new QLabel(tr("Installed Pets:"), petLibraryTab);
    leftCol->addWidget(installedPetsLabel_);

    petList_ = new QListWidget(petLibraryTab);
    petList_->setUniformItemSizes(true);
    petList_->setSpacing(3);
    petList_->setToolTip(tr("Each entry shows the pet name and its library folder ID."));
    leftCol->addWidget(petList_);

    importStatusLabel_ = new QLabel(petLibraryTab);
    importStatusLabel_->setWordWrap(true);
    importStatusLabel_->hide();
    leftCol->addWidget(importStatusLabel_);

    auto *btnImportLayout = new QHBoxLayout;
    btnImportFiles_ = new QPushButton(tr("Import Config + Sheet…"), petLibraryTab);
    btnImportFolder_ = new QPushButton(tr("Import Folder…"), petLibraryTab);
    btnImportLayout->addWidget(btnImportFiles_);
    btnImportLayout->addWidget(btnImportFolder_);
    leftCol->addLayout(btnImportLayout);

    auto *btnActionLayout = new QHBoxLayout;
    btnDeletePet_ = new QPushButton(tr("Delete Pet"), petLibraryTab);
    btnDeletePet_->setObjectName("dangerBtn");
    btnEditPetJson_ = new QPushButton(tr("Edit pet.json…"), petLibraryTab);
    btnEditPetJson_->setToolTip(tr("Edit the selected pet's configuration; changes reload instantly."));
    btnActionLayout->addWidget(btnEditPetJson_);
    btnActionLayout->addWidget(btnDeletePet_);
    leftCol->addLayout(btnActionLayout);

    petLayout->addLayout(leftCol, 2);

    // Right column: Live Preview, animation selector, details and apply
    auto *rightCol = new QVBoxLayout;
    previewLabel_ = new QLabel(tr("Pet Animation Preview:"), petLibraryTab);
    rightCol->addWidget(previewLabel_);

    previewWidget_ = new PetPreviewWidget(petLibraryTab);
    rightCol->addWidget(previewWidget_, 1);

    auto *animLayout = new QHBoxLayout;
    actionPreviewLabel_ = new QLabel(tr("Action Preview:"), petLibraryTab);
    animLayout->addWidget(actionPreviewLabel_);
    animCombo_ = new QComboBox(petLibraryTab);
    animLayout->addWidget(animCombo_, 1);
    fpsLabel_ = new QLabel(tr("FPS:"), petLibraryTab);
    animLayout->addWidget(fpsLabel_);
    animFpsSpin_ = new QSpinBox(petLibraryTab);
    animFpsSpin_->setRange(1, 30);
    animFpsSpin_->setSuffix(tr(" fps"));
    animFpsSpin_->setToolTip(tr("Playback speed for this animation"));
    animLayout->addWidget(animFpsSpin_);
    rightCol->addLayout(animLayout);

    animationFpsNoteLabel_ = new QLabel(tr("The matching live animation updates immediately; other animations use this rate when they next play."), petLibraryTab);
    animationFpsNoteLabel_->setWordWrap(true);
    rightCol->addWidget(animationFpsNoteLabel_);

    petInfoLabel_ = new QLabel(petLibraryTab);
    petInfoLabel_->setWordWrap(true);
    rightCol->addWidget(petInfoLabel_);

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
    rightCol->addWidget(btnApplyPet_);

    petLayout->addLayout(rightCol, 3);
    personalityLabel_ = new QLabel(tr("Personality:"), petLibraryTab);
    rightCol->addWidget(personalityLabel_);
    personalityCombo_ = new QComboBox(petLibraryTab);
    personalityCombo_->setObjectName("personalityCombo");
    personalityCombo_->addItem(tr("Balanced"), "balanced");
    personalityCombo_->addItem(tr("Lively"), "lively");
    personalityCombo_->addItem(tr("Quiet"), "quiet");
    personalityCombo_->addItem(tr("Focused"), "focused");
    rightCol->addWidget(personalityCombo_);
    connect(personalityCombo_, QOverload<int>::of(&QComboBox::activated), this, [this] {
        const QString id = currentSelectedPetId();
        if (id.isEmpty()) return;
        QSettings().setValue("pets/personality/" + id, personalityCombo_->currentData());
        emit companionSettingsChanged();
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
    connect(agentSearch_, &QLineEdit::textChanged, this, [this, agentScrollArea] {
        filterAgents();
        agentScrollArea->verticalScrollBar()->setValue(0);
    });
    agentGroupBox_ = new QGroupBox(tr("Agent connections"), agentScrollArea);
    agentGroupBox_->setAutoFillBackground(false);
    auto *groupLayout = new QVBoxLayout(agentGroupBox_);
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
    // Bottom close button
    auto *bottomLayout = new QHBoxLayout;
    bottomLayout->addStretch(1);
    btnClose_ = new QPushButton(tr("Close"), this);
    connect(btnClose_, &QPushButton::clicked, this, &QDialog::accept);
    bottomLayout->addWidget(btnClose_);
    mainLayout->addLayout(bottomLayout);

    // Connections
    connect(petList_, &QListWidget::currentItemChanged, this, &SettingsDialog::onPetSelected);
    connect(btnImportFiles_, &QPushButton::clicked, this, &SettingsDialog::onImportConfigAndSheet);
    connect(btnImportFolder_, &QPushButton::clicked, this, &SettingsDialog::onImportFolder);
    connect(btnDeletePet_, &QPushButton::clicked, this, &SettingsDialog::onDeletePet);
    connect(btnEditPetJson_, &QPushButton::clicked, this, &SettingsDialog::onEditPetJson);
    connect(btnApplyPet_, &QPushButton::clicked, this, &SettingsDialog::onApplyAsActivePet);
    connect(animCombo_, QOverload<int>::of(&QComboBox::currentIndexChanged), this, [this](int index) {
        if (index >= 0)
            onAnimationSelectionChanged(animCombo_->itemData(index).toString());
    });
    connect(animFpsSpin_, QOverload<int>::of(&QSpinBox::valueChanged), this, &SettingsDialog::onAnimationFpsChanged);
    connect(languageCombo_, QOverload<int>::of(&QComboBox::currentIndexChanged), this, &SettingsDialog::onLanguageComboChanged);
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
    emit companionSettingsChanged();
    emit agentFilterChanged();
    emit subagentPetSettingChanged(subagentPetCheck_->isChecked());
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

void SettingsDialog::onLanguageComboChanged(int) {
    // Will be applied when clicking Apply General Settings or immediately
}

void SettingsDialog::refreshPetsList() {
    petList_->clear();
    refreshPetQuotePackStatus();

    // Built-in default pet
    auto *defaultItem = new QListWidgetItem(tr("At-Pet (Built-in Default)"), petList_);
    defaultItem->setData(Qt::UserRole, QStringLiteral("default"));

    // Library pets
    QDir library(petLibraryPath());
    const QFileInfoList pets = library.entryInfoList(QDir::Dirs | QDir::NoDotAndDotDot, QDir::Name);
    QSettings settings;
    const QString currentSelected = settings.value("pet/selected").toString();

    QListWidgetItem *selectedItem = defaultItem;
    for (const QString &id : petcatalog::bundledIds()) {
        auto *item = new QListWidgetItem(tr("%1 (Built-in)").arg(petcatalog::name(id)), petList_);
        item->setData(Qt::UserRole, id);
        if (id == currentSelected) selectedItem = item;
    }
    for (const QFileInfo &pet : pets) {
        const QString id = pet.fileName();
        if (petcatalog::isBuiltin(id)) continue;
        const QString configPath = QDir(pet.absoluteFilePath()).filePath("pet.json");
        if (QFileInfo::exists(configPath)) {
            QString name = id;
            QFile f(configPath);
            if (f.open(QIODevice::ReadOnly)) {
                QJsonDocument d = QJsonDocument::fromJson(f.readAll());
                if (d.isObject() && !d.object().value("name").toString().isEmpty()) {
                    name = d.object().value("name").toString();
                }
            }
            auto *item = new QListWidgetItem(QStringLiteral("%1 (%2)").arg(name, id), petList_);
            item->setData(Qt::UserRole, id);
            if (id == currentSelected) selectedItem = item;
        }
    }

    petList_->setCurrentItem(selectedItem);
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
    const QSignalBlocker personalityBlocker(personalityCombo_);
    personalityCombo_->setCurrentIndex(qMax(0, personalityCombo_->findData(
        QSettings().value("pets/personality/" + id, "balanced").toString())));
    btnDeletePet_->setEnabled(!petcatalog::isBuiltin(id));
    btnEditPetJson_->setEnabled(!petcatalog::isBuiltin(id));
    petInfoBaseText_ = tr("Pet details are unavailable.");

    if (id == "default" || id.isEmpty()) {
        const QString dir = PetWindow::builtinPetDirectory();
        QFile f(QDir(dir).filePath("pet.json"));
        QJsonObject def;
        QString sprite;
        QString spritePath;
        if (f.open(QIODevice::ReadOnly)) {
            QByteArray data = f.readAll();
            if (data.startsWith("\xEF\xBB\xBF")) data.remove(0, 3);
            const QJsonDocument d = QJsonDocument::fromJson(data);
            if (d.isObject()) {
                def = PetWindow::withInferredAnimations(d.object());
                sprite = def.value("sprite").toString();
                if (sprite.isEmpty()) sprite = def.value("spriteSheet").toString();
                if (!sprite.isEmpty() && QFileInfo(sprite).fileName() == sprite)
                    spritePath = QDir(dir).filePath(sprite);
            }
        }
        previewWidget_->setPetDefinition(def, spritePath);
        if (def.isEmpty()) {
            QStringList localizedAnimations;
            for (const QString &animation : previewWidget_->availableAnimations())
                localizedAnimations.append(translatedAnimationName(animation));
            petInfoBaseText_ = tr("Name: Built-in At-Pet\nType: Dynamic vector rendering\nAnimations: %1")
                                   .arg(localizedAnimations.join(QStringLiteral(", ")));
        } else {
            int frameWidth = def.value("frameWidth").toInt();
            int frameHeight = def.value("frameHeight").toInt();
            const QJsonValue cell = def.value("cell");
            if (cell.isArray() && cell.toArray().size() >= 2) {
                if (frameWidth <= 0) frameWidth = cell.toArray().at(0).toInt(128);
                if (frameHeight <= 0) frameHeight = cell.toArray().at(1).toInt(128);
            } else if (cell.isObject()) {
                if (frameWidth <= 0) frameWidth = cell.toObject().value("width").toInt(128);
                if (frameHeight <= 0) frameHeight = cell.toObject().value("height").toInt(128);
            }
            if (frameWidth <= 0) frameWidth = 128;
            if (frameHeight <= 0) frameHeight = 128;
            petInfoBaseText_ = tr("Name: %1\nID: %2\nSpritesheet: %3\nCell Size: %4x%5\nDefault FPS: %6")
                                   .arg(def.value("name").toString(QStringLiteral("At-Pet")))
                                   .arg(QStringLiteral("default"))
                                   .arg(sprite)
                                   .arg(frameWidth)
                                   .arg(frameHeight)
                                   .arg(def.value("fps").toInt(8));
        }
    } else {
        const QString dir = petcatalog::directory(id);
        const QString configPath = QDir(dir).filePath("pet.json");
        QFile f(configPath);
        if (f.open(QIODevice::ReadOnly)) {
            QByteArray data = f.readAll();
            if (data.startsWith("\xEF\xBB\xBF")) data.remove(0, 3);
            QJsonDocument d = QJsonDocument::fromJson(data);
            if (d.isObject()) {
                QJsonObject def = PetWindow::withInferredAnimations(d.object());
                QString sprite = def.value("sprite").toString();
                if (sprite.isEmpty()) sprite = def.value("spriteSheet").toString();
                const QString fullSpritePath = QDir(dir).filePath(sprite);
                previewWidget_->setPetDefinition(def, fullSpritePath);

                int frameWidth = def.value("frameWidth").toInt();
                int frameHeight = def.value("frameHeight").toInt();
                const QJsonValue cell = def.value("cell");
                if (cell.isArray() && cell.toArray().size() >= 2) {
                    if (frameWidth <= 0) frameWidth = cell.toArray().at(0).toInt(128);
                    if (frameHeight <= 0) frameHeight = cell.toArray().at(1).toInt(128);
                } else if (cell.isObject()) {
                    const QJsonObject cellObj = cell.toObject();
                    if (frameWidth <= 0) frameWidth = cellObj.value("width").toInt(128);
                    if (frameHeight <= 0) frameHeight = cellObj.value("height").toInt(128);
                }
                if (frameWidth <= 0) frameWidth = 128;
                if (frameHeight <= 0) frameHeight = 128;

                petInfoBaseText_ = tr("Name: %1\nID: %2\nSpritesheet: %3\nCell Size: %4x%5\nDefault FPS: %6")
                                       .arg(def.value("name").toString(id))
                                       .arg(id)
                                       .arg(sprite)
                                       .arg(frameWidth)
                                       .arg(frameHeight)
                                       .arg(def.value("fps").toInt(8));
            }
        }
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
    const QString selectedAnimation = animCombo_->currentData().toString();
    const int defaultFps = previewWidget_->animationFps();
    const int fps = QSettings().value(animationFpsKey(id, selectedAnimation), defaultFps).toInt();
    animFpsSpin_->blockSignals(true);
    animFpsSpin_->setValue(qBound(1, fps, 30));
    animFpsSpin_->blockSignals(false);
    previewWidget_->setAnimationFps(fps);
    updatePetInfoAnimationFps();
}

void SettingsDialog::onAnimationSelectionChanged(const QString &animName) {
    if (animName.isEmpty()) return;
    previewWidget_->setAnimation(animName);
    const int defaultFps = previewWidget_->animationFps();
    const int fps = QSettings().value(animationFpsKey(currentSelectedPetId(), animName), defaultFps).toInt();
    animFpsSpin_->blockSignals(true);
    animFpsSpin_->setValue(qBound(1, fps, 30));
    animFpsSpin_->blockSignals(false);
    previewWidget_->setAnimationFps(fps);
    updatePetInfoAnimationFps();
}

void SettingsDialog::onAnimationFpsChanged(int fps) {
    const QString petId = currentSelectedPetId();
    const QString animName = animCombo_->currentData().toString();
    if (petId.isEmpty() || animName.isEmpty()) return;
    QSettings settings;
    settings.setValue(animationFpsKey(petId, animName), fps);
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
    QSettings().setValue("pet/selected", id == "default" ? QString() : id);
    emit petSwitched(id);
    QMessageBox::information(this, tr("Pet Switched"), tr("Successfully switched to %1!").arg(petList_->currentItem()->text()));
}

void SettingsDialog::onImportConfigAndSheet() {
    const QString configPath = QFileDialog::getOpenFileName(this, tr("Select pet.json"), {},
                                                             tr("Pet configuration (pet.json *.json);;JSON files (*.json)"));
    if (configPath.isEmpty()) return;
    const QString spritePath = QFileDialog::getOpenFileName(this, tr("Select spritesheet"),
                                                             QFileInfo(configPath).absolutePath(),
                                                             tr("Images (*.png *.webp *.jpg *.jpeg *.bmp)"));
    if (spritePath.isEmpty()) return;

    QFile configFile(configPath);
    if (!configFile.open(QIODevice::ReadOnly)) {
        QMessageBox::warning(this, tr("Invalid pet"), tr("Could not read the selected configuration."));
        return;
    }
    QByteArray configBytes = configFile.readAll();
    if (configBytes.startsWith("\xEF\xBB\xBF")) configBytes.remove(0, 3);
    QJsonParseError parseError;
    QJsonDocument document = QJsonDocument::fromJson(configBytes, &parseError);
    if (parseError.error != QJsonParseError::NoError || !document.isObject()) {
        QMessageBox::warning(this, tr("Invalid pet"), tr("The configuration is not valid JSON."));
        return;
    }
    QJsonObject definition = document.object();
    QImage spriteImage(spritePath);
    if (spriteImage.isNull()) {
        QMessageBox::warning(this, tr("Invalid spritesheet"), tr("The selected image could not be loaded."));
        return;
    }

    int frameWidth = definition.value("frameWidth").toInt();
    int frameHeight = definition.value("frameHeight").toInt();
    const QJsonValue cellValue = definition.value("cell");
    if (cellValue.isObject()) {
        const QJsonObject cell = cellValue.toObject();
        frameWidth = cell.value("width").toInt(frameWidth);
        frameHeight = cell.value("height").toInt(frameHeight);
    } else if (cellValue.isArray() && cellValue.toArray().size() >= 2) {
        const QJsonArray cell = cellValue.toArray();
        frameWidth = cell.at(0).toInt(frameWidth);
        frameHeight = cell.at(1).toInt(frameHeight);
    }
    if (frameWidth <= 0 || frameHeight <= 0 || frameWidth > spriteImage.width() || frameHeight > spriteImage.height()) {
        QMessageBox::warning(this, tr("Invalid pet"),
                             tr("frameWidth/frameHeight (or cell.width/cell.height) must fit the selected spritesheet."));
        return;
    }

    QString baseName = definition.value("name").toString(QFileInfo(configPath).completeBaseName());
    baseName = baseName.trimmed().replace(QRegularExpression("[^A-Za-z0-9._-]"), "-");
    if (baseName.isEmpty()) baseName = QStringLiteral("pet");
    QString id = baseName;
    QString destination = QDir(petLibraryPath()).filePath(id);
    int suffix = 2;
    while (petcatalog::isBuiltin(id) || QFileInfo::exists(destination)) {
        id = baseName + QStringLiteral("-%1").arg(suffix++);
        destination = QDir(petLibraryPath()).filePath(id);
    }
    if (!QDir().mkpath(destination)) {
        QMessageBox::critical(this, tr("Import failed"), tr("Could not create the pet library entry."));
        return;
    }

    const QString spriteName = QStringLiteral("spritesheet.") + QFileInfo(spritePath).suffix().toLower();
    if (!QFile::copy(spritePath, QDir(destination).filePath(spriteName))) {
        QDir(destination).removeRecursively();
        QMessageBox::critical(this, tr("Import failed"), tr("Could not copy the spritesheet."));
        return;
    }
    definition.insert("sprite", spriteName);
    definition.remove("spriteSheet");
    if (!definition.contains("name")) definition.insert("name", baseName);
    QSaveFile output(QDir(destination).filePath("pet.json"));
    const QByteArray normalized = QJsonDocument(definition).toJson(QJsonDocument::Indented);
    if (!output.open(QIODevice::WriteOnly) || output.write(normalized) != normalized.size() || !output.commit()) {
        output.cancelWriting();
        QDir(destination).removeRecursively();
        QMessageBox::critical(this, tr("Import failed"), tr("Could not save pet.json."));
        return;
    }

    refreshPetsList();
    for (int i = 0; i < petList_->count(); ++i) {
        if (petList_->item(i)->data(Qt::UserRole).toString() == id) {
            petList_->setCurrentRow(i);
            break;
        }
    }
    QSettings().setValue("pet/selected", id);
    emit petSwitched(id);
    importStatusLabel_->setText(tr("Imported and activated: %1").arg(baseName));
    importStatusLabel_->show();
    QMessageBox::information(this, tr("Import Successful"), tr("Pet '%1' was imported and is now the active desktop pet.").arg(baseName));
}

void SettingsDialog::onImportFolder() {
    const QString source = QFileDialog::getExistingDirectory(this, tr("Import a pet folder"));
    if (source.isEmpty()) return;
    if (!QFileInfo::exists(QDir(source).filePath("pet.json"))) {
        QMessageBox::warning(this, tr("Invalid pet"), tr("The selected folder must contain pet.json."));
        return;
    }

    const QString baseName = QFileInfo(source).fileName().replace(QRegularExpression("[^A-Za-z0-9._-]"), "-");
    QString id = baseName.isEmpty() ? QStringLiteral("pet") : baseName;
    QString destination = QDir(petLibraryPath()).filePath(id);
    int suffix = 2;
    while (petcatalog::isBuiltin(id) || QFileInfo::exists(destination)) {
        id = baseName + QStringLiteral("-%1").arg(suffix++);
        destination = QDir(petLibraryPath()).filePath(id);
    }
    if (!copyDirRecursive(source, destination)) {
        QDir(destination).removeRecursively();
        QMessageBox::critical(this, tr("Import failed"), tr("Could not copy the pet folder."));
        return;
    }

    refreshPetsList();
    for (int i = 0; i < petList_->count(); ++i) {
        if (petList_->item(i)->data(Qt::UserRole).toString() == id) {
            petList_->setCurrentRow(i);
            break;
        }
    }
    QSettings().setValue("pet/selected", id);
    emit petSwitched(id);
    importStatusLabel_->setText(tr("Imported and activated: %1").arg(baseName));
    importStatusLabel_->show();
    QMessageBox::information(this, tr("Import Successful"), tr("Pet folder '%1' was imported and is now the active desktop pet.").arg(baseName));
}

void SettingsDialog::onDeletePet() {
    const QString id = currentSelectedPetId();
    if (petcatalog::isBuiltin(id) || !petid::isSafe(id)) return;

    const auto answer = QMessageBox::question(this, tr("Delete pet"),
        tr("Remove %1 from your pet library? This cannot be undone.").arg(id));
    if (answer != QMessageBox::Yes) return;

    QSettings settings;
    if (settings.value("pet/selected").toString() == id) {
        settings.setValue("pet/selected", QString());
        emit petSwitched(QStringLiteral("default"));
    }
    QDir(QDir(petLibraryPath()).filePath(id)).removeRecursively();
    QuotePack::removeForPet(id);
    refreshPetsList();
}

void SettingsDialog::onEditPetJson() {
    const QString id = currentSelectedPetId();
    if (petcatalog::isBuiltin(id) || !petid::isSafe(id)) return;
    const QString path = QDir(QDir(petLibraryPath()).filePath(id)).filePath("pet.json");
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
    const uitheme::Palette palette = uitheme::resolvePalette(uitheme::modeFromSettings());
    for (auto it = agentConnectionLabels_.cbegin(); it != agentConnectionLabels_.cend(); ++it) {
        const QJsonObject connection = agentConnections_.value(it.key()).toObject();
        const QString status = connection.value("status").toString();
        QString text = tr("Not connected");
        QColor color = palette.textFaint;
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

void SettingsDialog::retranslateUi() {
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
    previewLabel_->setText(tr("Pet Animation Preview:"));
    actionPreviewLabel_->setText(tr("Action Preview:"));
    fpsLabel_->setText(tr("FPS:"));
    animFpsSpin_->setSuffix(tr(" fps"));
    animFpsSpin_->setToolTip(tr("Playback speed for this animation"));
    animationFpsNoteLabel_->setText(tr("The matching live animation updates immediately; other animations use this rate when they next play."));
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

void SettingsDialog::changeEvent(QEvent *event) {
    if (event->type() == QEvent::LanguageChange)
        retranslateUi();
    QDialog::changeEvent(event);
}

void SettingsDialog::showTasks() { tabWidget_->setCurrentIndex(3); }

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
