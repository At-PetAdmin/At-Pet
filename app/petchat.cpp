#include "petchat.h"
#include "petwindow.h"
#include "theme.h"

#include <QHostAddress>
#include <QJsonDocument>
#include <QKeyEvent>
#include <QLabel>
#include <QNetworkAccessManager>
#include <QNetworkReply>
#include <QPlainTextEdit>
#include <QPushButton>
#include <QScrollBar>
#include <QSettings>
#include <QTextCursor>
#include <QVBoxLayout>

#ifdef Q_OS_WIN
#include <qt_windows.h>
#include <wincrypt.h>
#endif

namespace {
constexpr int maxTurns = 12;
constexpr int maxResponseBytes = 1024 * 1024;
constexpr auto providerKey = "chat/provider";

bool isLocal(const QUrl &url) {
    return url.host() == "localhost" || QHostAddress(url.host()).isLoopback();
}

// Keep the credential and its destination together in one user-bound settings value.
QByteArray protect(QByteArray bytes, bool encrypt) {
#ifdef Q_OS_WIN
    DATA_BLOB input{DWORD(bytes.size()), reinterpret_cast<BYTE *>(bytes.data())};
    DATA_BLOB output{};
    const bool ok = encrypt
        ? CryptProtectData(&input, nullptr, nullptr, nullptr, nullptr, CRYPTPROTECT_UI_FORBIDDEN, &output)
        : CryptUnprotectData(&input, nullptr, nullptr, nullptr, nullptr, CRYPTPROTECT_UI_FORBIDDEN, &output);
    if (!ok) return {};
    const QByteArray result(reinterpret_cast<const char *>(output.pbData), output.cbData);
    LocalFree(output.pbData);
    return result;
#else
    Q_UNUSED(bytes);
    Q_UNUSED(encrypt);
    return {};
#endif
}

QJsonObject message(const QString &role, const QString &text) {
    return {{"role", role}, {"content", text}};
}
}

QString chatPromptKey(const QString &petId) {
    return "chat/prompts/" + QString::fromLatin1(QUrl::toPercentEncoding(petId));
}

QUrl ChatProvider::endpoint() const {
    QUrl url(baseUrl, QUrl::StrictMode);
    if (!url.isValid() || url.host().isEmpty() || !url.userInfo().isEmpty() ||
        url.hasQuery() || url.hasFragment() || url.port() == 0 ||
        (url.scheme() != "https" && !(url.scheme() == "http" && isLocal(url)))) return {};
    QString path = url.path(QUrl::FullyEncoded);
    while (path.endsWith('/')) path.chop(1);
    if (path.isEmpty()) path = "/v1";
    if (!path.endsWith("/chat/completions")) path += "/chat/completions";
    url.setPath(path, QUrl::StrictMode);
    return url;
}

bool ChatProvider::isValid() const {
    const auto url = endpoint();
    if (model.trimmed().isEmpty() || !url.isValid() || (key.isEmpty() && !isLocal(url))) return false;
    for (const QChar ch : key)
        if (ch.unicode() < 33 || ch.unicode() > 126) return false;
    return true;
}

ChatProvider ChatProvider::load() {
    const auto data = QSettings().value(providerKey).toByteArray();
    if (data.isEmpty()) return {};
    const auto obj = QJsonDocument::fromJson(protect(data, false)).object();
    return {obj.value("model").toString(), obj.value("url").toString(), obj.value("key").toString()};
}

bool ChatProvider::save() const {
    QSettings settings;
    if (model.isEmpty() && baseUrl.isEmpty() && key.isEmpty()) {
        settings.remove(providerKey);
    } else {
        if (!isValid()) return false;
        const QJsonObject obj{{"model", model}, {"url", baseUrl}, {"key", key}};
        const auto data = protect(QJsonDocument(obj).toJson(QJsonDocument::Compact), true);
        if (data.isEmpty()) return false;
        settings.setValue(providerKey, data);
    }
    settings.sync();
    return settings.status() == QSettings::NoError;
}

PetChat::PetChat(PetWindow *pet)
    : QDialog(pet), id_(pet->petId()), name_(pet->petName()),
      network_(new QNetworkAccessManager(this)) {
    setAttribute(Qt::WA_DeleteOnClose);
    resize(460, 500);
    setStyleSheet(uitheme::settingsDialogStyle(uitheme::resolvePalette(uitheme::modeFromSettings())));
    auto *layout = new QVBoxLayout(this);
    layout->setContentsMargins(16, 16, 16, 16);
    layout->setSpacing(10);
    auto *header = new QHBoxLayout;
    model_ = new QLabel;
    model_->setTextFormat(Qt::PlainText);
    model_->setSizePolicy(QSizePolicy::Ignored, QSizePolicy::Preferred);
    clear_ = new QPushButton;
    settings_ = new QPushButton;
    header->addWidget(model_, 1);
    header->addWidget(clear_);
    header->addWidget(settings_);
    layout->addLayout(header);

    transcript_ = new QPlainTextEdit;
    transcript_->setObjectName("chatTranscript");
    transcript_->setReadOnly(true);
    layout->addWidget(transcript_, 1);
    status_ = new QLabel;
    status_->setWordWrap(true);
    status_->setTextFormat(Qt::PlainText);
    layout->addWidget(status_);
    auto *composer = new QHBoxLayout;
    input_ = new QPlainTextEdit;
    input_->setObjectName("chatInput");
    input_->setFixedHeight(78);
    input_->setTabChangesFocus(true);
    input_->installEventFilter(this);
    send_ = new QPushButton;
    send_->setObjectName("primaryBtn");
    for (auto *button : {send_, clear_, settings_}) button->setAutoDefault(false);
    composer->addWidget(input_, 1);
    composer->addWidget(send_);
    layout->addLayout(composer);
    connect(clear_, &QPushButton::clicked, this, &PetChat::clearChat);
    connect(settings_, &QPushButton::clicked, this, &PetChat::settingsRequested);
    connect(send_, &QPushButton::clicked, this, [this] {
        if (reply_) reply_->abort();
        else send();
    });
    connect(this, &QDialog::finished, this, &PetChat::clearChat);
    reloadSettings();
}

void PetChat::translateUi() {
    setWindowTitle(tr("Chat with %1").arg(name_));
    clear_->setText(tr("Clear"));
    settings_->setText(tr("Settings"));
    send_->setText(reply_ ? tr("Stop") : tr("Send"));
    input_->setPlaceholderText(tr("Enter to send · Shift+Enter for a new line"));
    transcript_->setPlaceholderText(tr("Say hello to %1. Closing this window clears the conversation.").arg(name_));
    if (reply_) status_->setText(tr("%1 is thinking…").arg(name_));
}

void PetChat::changeEvent(QEvent *event) {
    QDialog::changeEvent(event);
    if (event->type() == QEvent::LanguageChange) translateUi();
}

void PetChat::reloadSettings() {
    const auto next = ChatProvider::load();
    const auto prompt = QSettings().value(chatPromptKey(id_)).toString();
    if (next.model != provider_.model || next.baseUrl != provider_.baseUrl ||
        next.key != provider_.key || prompt != prompt_) {
        clearChat();
        provider_ = next;
        prompt_ = prompt;
    }
    model_->setText(name_ + QStringLiteral("  ·  ") + provider_.model);
    model_->setToolTip(provider_.baseUrl);
    translateUi();
    input_->setFocus();
    if (!provider_.isValid()) close();
}

void PetChat::clearChat() {
    if (reply_) {
        disconnect(reply_, nullptr, this, nullptr);
        reply_->abort();
        reply_->deleteLater();
        reply_ = nullptr;
    }
    history_ = {};
    transcript_->clear();
    input_->clear();
    input_->setReadOnly(false);
    status_->clear();
    send_->setText(tr("Send"));
    input_->setFocus();
}

bool PetChat::eventFilter(QObject *object, QEvent *event) {
    if (object == input_ && event->type() == QEvent::KeyPress) {
        const auto *key = static_cast<QKeyEvent *>(event);
        if ((key->key() == Qt::Key_Return || key->key() == Qt::Key_Enter) &&
            !(key->modifiers() & Qt::ShiftModifier)) {
            if (!key->isAutoRepeat()) send();
            return true;
        }
    }
    return QDialog::eventFilter(object, event);
}

void PetChat::appendMessage(const QString &speaker, const QString &text) {
    QTextCursor cursor(transcript_->document());
    cursor.movePosition(QTextCursor::End);
    if (!cursor.atStart()) cursor.insertText("\n\n");
    QTextCharFormat heading;
    heading.setFontWeight(QFont::DemiBold);
    const auto palette = uitheme::resolvePalette(uitheme::modeFromSettings());
    heading.setForeground(speaker == name_ ? palette.accent : palette.textSecondary);
    cursor.insertText(speaker + "\n", heading);
    cursor.insertText(text, QTextCharFormat{});
    auto *scroll = transcript_->verticalScrollBar();
    scroll->setValue(scroll->maximum());
}

void PetChat::send() {
    const QString text = input_->toPlainText().trimmed();
    if (reply_ || text.isEmpty() || !provider_.isValid()) return;
    const auto system = prompt_.isEmpty()
        ? tr("You are %1, the user's desktop pet. Reply briefly and warmly in the user's language.").arg(name_)
        : prompt_;
    QJsonArray messages = history_;
    messages.prepend(message("system", system));
    messages.append(message("user", text));
    const QJsonObject body{{"model", provider_.model}, {"messages", messages}, {"stream", false}};
    QNetworkRequest request(provider_.endpoint());
    request.setHeader(QNetworkRequest::ContentTypeHeader, "application/json");
    request.setAttribute(QNetworkRequest::RedirectPolicyAttribute, QNetworkRequest::ManualRedirectPolicy);
    request.setTransferTimeout(90000);
    if (!provider_.key.isEmpty()) request.setRawHeader("Authorization", "Bearer " + provider_.key.toLatin1());
    input_->setReadOnly(true);
    reply_ = network_->post(request, QJsonDocument(body).toJson(QJsonDocument::Compact));
    connect(reply_, &QNetworkReply::readyRead, this, [this] {
        if (reply_->bytesAvailable() > maxResponseBytes) reply_->abort();
    });
    connect(reply_, &QNetworkReply::finished, this, &PetChat::finish);
    translateUi();
}

void PetChat::finish() {
    auto *reply = reply_;
    reply_ = nullptr;
    reply->deleteLater();
    input_->setReadOnly(false);
    input_->setFocus();
    send_->setText(tr("Send"));
    const int code = reply->attribute(QNetworkRequest::HttpStatusCodeAttribute).toInt();
    // Provider errors may echo credentials or prompt contents. Never display their raw body.
    if (reply->bytesAvailable() > maxResponseBytes)
        status_->setText(tr("The reply was too large. Try a shorter question."));
    else if (reply->error() == QNetworkReply::OperationCanceledError)
        status_->setText(tr("Request stopped or timed out. You can send again."));
    else if (code == 401 || code == 403)
        status_->setText(tr("Access denied. Check your API key and model access."));
    else if (code == 429)
        status_->setText(tr("Rate limit reached. Check your quota or try later."));
    else if (code && (code < 200 || code >= 300))
        status_->setText(tr("Provider returned HTTP %1. Check the Base URL and model ID.").arg(code));
    else if (!code || reply->error() != QNetworkReply::NoError)
        status_->setText(tr("Could not connect. Check the provider address and network."));
    else {
        const auto data = QJsonDocument::fromJson(reply->readAll()).object();
        const auto answer = data.value("choices").toArray().at(0).toObject()
                                .value("message").toObject().value("content").toString().trimmed();
        if (answer.isEmpty()) {
            status_->setText(tr("No text reply. Check that the model supports Chat Completions."));
            return;
        }
        const QString text = input_->toPlainText().trimmed();
        history_.append(message("user", text));
        history_.append(message("assistant", answer));
        while (history_.size() > 2 * maxTurns) {
            history_.removeFirst();
            history_.removeFirst();
        }
        appendMessage(tr("You"), text);
        appendMessage(name_, answer);
        input_->clear();
        status_->clear();
    }
}
