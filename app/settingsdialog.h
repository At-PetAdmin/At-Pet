#pragma once

#include "agentdiscovery.h"
#include "theme.h"
#include "petlibrary.h"

#include <QColor>
#include <QDialog>
#include <QHash>
#include <QImage>
#include <QJsonObject>
#include <QMap>
#include <QSet>
#include <QTimer>
#include <QVector>
#include <functional>

class QButtonGroup;
class ChatSettings;
class SettingsTitleBar;
class QCheckBox;
class QComboBox;
class QDoubleSpinBox;
class QGroupBox;
class QLabel;
class QLineEdit;
class QListWidget;
class QListWidgetItem;
class QPushButton;
class QSpinBox;
class QTabWidget;
class QTableWidget;

class PetPreviewWidget final : public QWidget {
    Q_OBJECT

public:
    explicit PetPreviewWidget(QWidget *parent = nullptr);

    void setPetDefinition(const QJsonObject &definition, const QString &spriteSheetPath);
    void setAnimation(const QString &animName);
    void setAnimationFps(int fps);
    void setSizePercent(int percent) { sizeFactor_ = percent / 100.0; update(); }
    void setChrome(const QColor &cardBackground, const QColor &cardBorder,
                   const QColor &checkerA, const QColor &checkerB);
    int animationFps() const;
    QString currentAnimation() const { return currentAnimation_; }
    QStringList availableAnimations() const;

protected:
    void paintEvent(QPaintEvent *event) override;

private:
    void tick();
    void updateFrames();

    QJsonObject definition_;
    QImage spriteSheet_;
    QString currentAnimation_ = QStringLiteral("idle");
    QTimer timer_;
    int frame_ = 0;
    int frameWidth_ = 128;
    int frameHeight_ = 128;
    qreal scale_ = 1.0;
    qreal sizeFactor_ = 1.0;
    QVector<int> frames_;
    QColor cardColor_ = QColor(0xff, 0xff, 0xff);
    QColor cardBorderColor_ = QColor(0xe4, 0xe4, 0xe4);
    QColor checkerA_ = QColor(0xf0, 0xf0, 0xf0);
    QColor checkerB_ = QColor(0xe7, 0xe7, 0xe7);
};

class SettingsDialog final : public QDialog {
    Q_OBJECT

public:
    explicit SettingsDialog(QWidget *parent = nullptr,
                            std::function<agentdiscovery::Result()> scanAgents = agentdiscovery::scan);

signals:
    void personalityChanged();
    void chatSettingsChanged();
    void petSizeChanged(const QString &petId);
    void petSwitched(const QString &petId);
    void languageChanged(const QString &language);
    void autoDoNotDisturbToggled(bool enabled);
    void gravityToggled(bool enabled);
    void gravityScaleChanged(qreal scale);
    void completionSoundToggled(bool enabled);
    void localApiSettingsChanged(quint16 port, bool authenticationRequired);
    void agentFilterChanged();
    void agentGatewayToggled(bool enabled);
    void animationFpsChanged(const QString &petId, const QString &animation, int fps);
    void quotePackImported(const QString &path);

public slots:
    void refreshPetsList();
    void setTasks(const QJsonObject &state);
    void showTasks();
    void showChatSettings(const QString &petId);
    // Adopt the authoritative state owned by the window that created this dialog. These never
    // emit the matching signal, so pushing state cannot loop back.
    void setGravityEnabled(bool enabled);
    void setLanguage(const QString &language);
    void setAgentConnections(const QJsonObject &connections);

protected:
    void changeEvent(QEvent *event) override;
    void paintEvent(QPaintEvent *) override;
    void showEvent(QShowEvent *event) override;

private slots:
    void onPetSelected(QListWidgetItem *current, QListWidgetItem *previous);
    void onDeletePet();
    void onEditPetJson();
    void onApplyAsActivePet();
    void onAnimationSelectionChanged(const QString &animName);
    void onAnimationFpsChanged(int fps);
    void onSaveGeneralSettings();
    void onImportQuotePack();
    void onImportPetQuotePack();
    void onResetPetQuotePack();

private:
    void importPet(petlibrary::Source source);
    void setupUi();
    void loadSettings();
    void saveSettings();
    void applyStyle();
    void translateMaterials();
    void translateCaption();
    SettingsTitleBar *titleBar_ = nullptr;
    QButtonGroup *materials_ = nullptr;
    QLabel *materialLabel_ = nullptr;
    uitheme::Material material_ = uitheme::Material::Frosted;
    bool nativeBackdrop_ = false;
    bool dark_ = false;
    void retranslateUi();
    void refreshQuotePackStatus();
    void refreshPetQuotePackStatus();
    void updateAgentDescriptions();
    void updateAgentConnectionLabels();
    void scanLocalAgents();
    void setExternalAgentCards(const agentdiscovery::Result &agents);
    QString externalAgentDescription(const QString &key) const;
    void updateAgentDiscoveryLabel();
    void configureAgents(const QStringList &keys);
    void showAgentGuide(const QString &key);
    void filterAgents();
    bool agentDetected(const QString &key) const;
    void updateAgentSetupUi();
    void updatePetInfoAnimationFps();
    QString currentSelectedPetId() const;

    // Tabs
    QTableWidget *tasksTable_ = nullptr;
    QLabel *tasksNote_ = nullptr;
    QCheckBox *permissionForwardingCheck_ = nullptr;
    QHash<QString, QComboBox *> agentPetCombos_;
    QComboBox *personalityCombo_ = nullptr;
    QLabel *personalityLabel_ = nullptr;
    QTabWidget *tabWidget_ = nullptr;
    ChatSettings *chatSettings_ = nullptr;

    // Pet Library & Preview tab
    QListWidget *petList_ = nullptr;
    QLabel *installedPetsLabel_ = nullptr;
    QLabel *previewLabel_ = nullptr;
    QLabel *actionPreviewLabel_ = nullptr;
    QLabel *fpsLabel_ = nullptr;
    QLabel *animationFpsNoteLabel_ = nullptr;
    PetPreviewWidget *previewWidget_ = nullptr;
    QComboBox *animCombo_ = nullptr;
    QSpinBox *animFpsSpin_ = nullptr;
    QLabel *sizeLabel_ = nullptr;
    QSpinBox *sizePercent_ = nullptr;
    QPushButton *resetSize_ = nullptr;
    QLabel *petInfoLabel_ = nullptr;
    QLabel *importStatusLabel_ = nullptr;
    QPushButton *btnApplyPet_ = nullptr;
    QPushButton *btnImportFiles_ = nullptr;
    QPushButton *btnImportFolder_ = nullptr;
    QPushButton *btnDeletePet_ = nullptr;
    QPushButton *btnEditPetJson_ = nullptr;
    QString petInfoBaseText_;
    QGroupBox *petQuotePackGroupBox_ = nullptr;
    QLabel *petQuotePackStatusLabel_ = nullptr;
    QPushButton *btnImportPetQuotePack_ = nullptr;
    QPushButton *btnResetPetQuotePack_ = nullptr;

    // Agent Monitoring Settings tab
    QLabel *agentHeaderLabel_ = nullptr;
    QCheckBox *agentGatewayCheck_ = nullptr;
    QPushButton *btnScanAgents_ = nullptr;
    QPushButton *btnTokensUsage_ = nullptr;
    QLabel *agentDiscoveryLabel_ = nullptr;
    std::function<agentdiscovery::Result()> scanAgents_;
    QSet<QString> detectedAgents_;
    QSet<QString> workBuddyEditions_;
    QSet<QString> inaccessibleDesktopAgents_;
    QMap<QString, QString> externalAgentNames_;
    QHash<QString, QWidget *> externalAgentCards_;
    QLabel *agentSearchEmpty_ = nullptr;
    bool agentsScanned_ = false;
    QGroupBox *agentGroupBox_ = nullptr;
    QHash<QString, QCheckBox *> agentCheckboxes_;
    QHash<QString, QLabel *> agentDescriptionLabels_;
    QHash<QString, QLabel *> agentConnectionLabels_;
    QJsonObject agentConnections_;
    QCheckBox *subagentPetCheck_ = nullptr;
    QPushButton *btnSaveAgents_ = nullptr;
    QLineEdit *agentSearch_ = nullptr;
    QLabel *agentSummary_ = nullptr;
    QLabel *agentSetupResult_ = nullptr;
    QPushButton *btnConfigureAgents_ = nullptr;
    QHash<QString, QWidget *> agentCards_;
    QHash<QString, QPushButton *> agentSetupButtons_;
    QHash<QString, QPushButton *> agentGuideButtons_;

    // General Settings tab
    QGroupBox *preferencesGroupBox_ = nullptr;
    QLabel *languageLabel_ = nullptr;
    QLabel *themeLabel_ = nullptr;
    QLabel *apiPortLabel_ = nullptr;
    QComboBox *languageCombo_ = nullptr;
    QComboBox *themeCombo_ = nullptr;
    QCheckBox *autoDndCheck_ = nullptr;
    QCheckBox *gravityCheck_ = nullptr;
    QLabel *gravityScaleLabel_ = nullptr;
    QDoubleSpinBox *gravityScaleSpin_ = nullptr;
    QCheckBox *completionSoundCheck_ = nullptr;
    QSpinBox *apiPortSpin_ = nullptr;
    QGroupBox *securityOptionsGroupBox_ = nullptr;
    QCheckBox *apiAuthenticationCheck_ = nullptr;
    QGroupBox *quotePackGroupBox_ = nullptr;
    QLabel *quotePackDescriptionLabel_ = nullptr;
    QLabel *quotePackStatusLabel_ = nullptr;
    QPushButton *btnImportQuotePack_ = nullptr;
    QPushButton *btnSaveGeneral_ = nullptr;
    QPushButton *btnClose_ = nullptr;
};
