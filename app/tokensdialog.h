#pragma once

#include <QDialog>
#include <QProcess>

class QLabel;
class QPlainTextEdit;
class QPushButton;

class TokensDialog final : public QDialog {
    Q_OBJECT

public:
    explicit TokensDialog(QWidget *parent = nullptr);

    void reject() override;

private:
    void refreshCli();
    void run(const QStringList &arguments, const QString &status);
    void readOutput();
    void setRunning(bool running);

    QProcess process_;
    QString program_;
    QByteArray outputBytes_;
    bool stopRequested_ = false;
    QLabel *status_;
    QPlainTextEdit *output_;
    QPushButton *login_;
    QPushButton *preview_;
    QPushButton *upload_;
    QPushButton *copyInstall_;
    QPushButton *refresh_;
    QPushButton *stop_;
    QPushButton *close_;
};
