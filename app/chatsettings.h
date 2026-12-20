#pragma once

#include <QHash>
#include <QWidget>

class QComboBox;
class QGroupBox;
class QLabel;
class QLineEdit;
class QListWidget;
class QPlainTextEdit;
class QPushButton;

class ChatSettings final : public QWidget {
    Q_OBJECT
public:
    explicit ChatSettings(QWidget *parent = nullptr);
    void refreshPets(const QListWidget *list);
    void selectPet(const QString &id);

signals:
    void saved();

protected:
    void changeEvent(QEvent *event) override;

private:
    void translateUi();
    void loadPrompt();
    void save();

    QGroupBox *providerGroup_;
    QGroupBox *promptGroup_;
    QLabel *help_;
    QLabel *modelLabel_;
    QLabel *status_;
    QLineEdit *model_;
    QLineEdit *url_;
    QLineEdit *key_;
    QComboBox *pets_;
    QPlainTextEdit *prompt_;
    QPushButton *save_;
    QHash<QString, QString> drafts_;
};
