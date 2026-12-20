#pragma once

#include <QDialog>
#include <QJsonArray>
#include <QUrl>

class QLabel;
class QNetworkAccessManager;
class QNetworkReply;
class QPlainTextEdit;
class QPushButton;
class PetWindow;

struct ChatProvider {
    QString model;
    QString baseUrl;
    QString key;

    QUrl endpoint() const;
    bool isValid() const;
    static ChatProvider load();
    bool save() const;
};

QString chatPromptKey(const QString &petId);

class PetChat final : public QDialog {
    Q_OBJECT
public:
    explicit PetChat(PetWindow *pet);
    void reloadSettings();

signals:
    void settingsRequested();

protected:
    bool eventFilter(QObject *object, QEvent *event) override;
    void changeEvent(QEvent *event) override;

private:
    void translateUi();
    void send();
    void finish();
    void clearChat();
    void appendMessage(const QString &speaker, const QString &text);

    const QString id_;
    const QString name_;
    ChatProvider provider_;
    QString prompt_;
    QJsonArray history_;
    QNetworkAccessManager *network_;
    QNetworkReply *reply_ = nullptr;
    QLabel *model_;
    QLabel *status_;
    QPlainTextEdit *transcript_;
    QPlainTextEdit *input_;
    QPushButton *send_;
    QPushButton *clear_;
    QPushButton *settings_;
};
