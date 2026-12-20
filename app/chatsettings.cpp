#include "chatsettings.h"
#include "petchat.h"

#include <QComboBox>
#include <QEvent>
#include <QFormLayout>
#include <QGroupBox>
#include <QLabel>
#include <QLineEdit>
#include <QListWidget>
#include <QPlainTextEdit>
#include <QPushButton>
#include <QSettings>
#include <QSignalBlocker>
#include <QVBoxLayout>

ChatSettings::ChatSettings(QWidget *parent) : QWidget(parent) {
    auto *layout = new QVBoxLayout(this);
    layout->setContentsMargins(16, 16, 16, 16);
    layout->setSpacing(14);
    providerGroup_ = new QGroupBox;
    auto *form = new QFormLayout(providerGroup_);
    form->setVerticalSpacing(12);
    form->setFieldGrowthPolicy(QFormLayout::AllNonFixedFieldsGrow);
    help_ = new QLabel;
    help_->setWordWrap(true);
    form->addRow(help_);
    const auto provider = ChatProvider::load();
    modelLabel_ = new QLabel;
    model_ = new QLineEdit(provider.model);
    model_->setObjectName("chatModel");
    url_ = new QLineEdit(provider.baseUrl);
    url_->setObjectName("chatBaseUrl");
    url_->setPlaceholderText("https://api.openai.com/v1");
    key_ = new QLineEdit(provider.key);
    key_->setObjectName("chatKey");
    key_->setEchoMode(QLineEdit::Password);
    form->addRow(modelLabel_, model_);
    form->addRow("Base URL", url_);
    form->addRow("API Key", key_);
    layout->addWidget(providerGroup_);

    promptGroup_ = new QGroupBox;
    auto *prompts = new QVBoxLayout(promptGroup_);
    pets_ = new QComboBox;
    pets_->setObjectName("chatPet");
    pets_->setSizeAdjustPolicy(QComboBox::AdjustToMinimumContentsLengthWithIcon);
    prompt_ = new QPlainTextEdit;
    prompt_->setObjectName("chatPrompt");
    prompt_->setTabChangesFocus(true);
    prompts->addWidget(pets_);
    prompts->addWidget(prompt_, 1);
    layout->addWidget(promptGroup_, 1);

    auto *actions = new QHBoxLayout;
    status_ = new QLabel;
    status_->setObjectName("chatSaveStatus");
    status_->setWordWrap(true);
    actions->addWidget(status_, 1);
    save_ = new QPushButton;
    save_->setObjectName("primaryBtn");
    save_->setAutoDefault(false);
    actions->addWidget(save_);
    layout->addLayout(actions);
    translateUi();

    connect(pets_, &QComboBox::currentIndexChanged, this, &ChatSettings::loadPrompt);
    connect(prompt_, &QPlainTextEdit::textChanged, this, [this] {
        drafts_.insert(pets_->currentData().toString(), prompt_->toPlainText());
        status_->clear();
    });
    for (auto *edit : {model_, key_})
        connect(edit, &QLineEdit::textChanged, status_, &QLabel::clear);
    // Never silently reuse a saved credential after editing its destination.
    connect(url_, &QLineEdit::textChanged, this, [this] {
        status_->clear();
        if (!key_->isModified() && !key_->text().isEmpty()) {
            key_->setText({});
            status_->setText(tr("Base URL changed. Enter the key for this provider."));
        }
    });
    connect(save_, &QPushButton::clicked, this, &ChatSettings::save);
}

void ChatSettings::refreshPets(const QListWidget *list) {
    const QSignalBlocker blocker(pets_);
    const QString selected = pets_->currentData().toString();
    pets_->clear();
    for (int i = 0; i < list->count(); ++i) {
        const auto *item = list->item(i);
        pets_->addItem(item->icon(), item->text(), item->data(Qt::UserRole));
    }
    const int index = pets_->findData(selected);
    pets_->setCurrentIndex(index >= 0 ? index : list->currentRow());
    loadPrompt();
}

void ChatSettings::selectPet(const QString &id) {
    const int index = pets_->findData(id);
    if (index >= 0) pets_->setCurrentIndex(index);
}

void ChatSettings::loadPrompt() {
    const QString id = pets_->currentData().toString();
    const QSignalBlocker blocker(prompt_);
    prompt_->setPlainText(drafts_.contains(id) ? drafts_.value(id)
                                              : QSettings().value(chatPromptKey(id)).toString());
}

void ChatSettings::save() {
    const ChatProvider provider{model_->text().trimmed(), url_->text().trimmed(), key_->text().trimmed()};
    const bool disabled = provider.model.isEmpty() && provider.baseUrl.isEmpty() && provider.key.isEmpty();
    if (!disabled && !provider.isValid()) {
        status_->setText(tr("Check the model ID, HTTPS Base URL and API key. Only localhost allows HTTP or an empty key."));
        return;
    }
    if (!provider.save()) {
        status_->setText(tr("Could not save the provider. Check your Windows account and settings."));
        return;
    }
    QSettings settings;
    for (auto it = drafts_.cbegin(); it != drafts_.cend(); ++it) {
        if (it.value().trimmed().isEmpty()) settings.remove(chatPromptKey(it.key()));
        else settings.setValue(chatPromptKey(it.key()), it.value().trimmed());
    }
    settings.sync();
    if (settings.status() != QSettings::NoError) {
        status_->setText(tr("Could not save the prompts."));
        return;
    }
    drafts_.clear();
    key_->setModified(false);
    status_->setText(disabled ? tr("Provider cleared. Prompts saved.") : tr("Saved. Double-click a pet to chat."));
    emit saved();
}

void ChatSettings::translateUi() {
    providerGroup_->setTitle(tr("Shared model provider"));
    help_->setText(tr("Use an OpenAI-compatible Chat Completions API. Your messages and this pet's prompt go to the provider when you send. Clear all three fields and save to disconnect."));
    modelLabel_->setText(tr("Model ID"));
    model_->setPlaceholderText(tr("Model ID from your provider"));
    key_->setPlaceholderText(tr("Stored with Windows account protection"));
    promptGroup_->setTitle(tr("System prompt for each pet"));
    prompt_->setPlaceholderText(tr("Describe how this pet should speak and behave. Leave blank for the default companion. You can edit several pets before saving."));
    save_->setText(tr("Save chat settings"));
}

void ChatSettings::changeEvent(QEvent *event) {
    QWidget::changeEvent(event);
    if (event->type() == QEvent::LanguageChange) translateUi();
}
