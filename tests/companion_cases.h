#pragma once
#include <QTest>
#include <QComboBox>
#include <QCheckBox>
#include <QTabWidget>
#include <QTableWidget>
#include <QListWidget>
#include "testsettings.h"
#include "chatsettings.h"
#include <QJsonDocument>
#include <QLabel>
#include <QPlainTextEdit>
#include <QPushButton>
#include <QSpinBox>
#include <QTcpSocket>

class CompanionTest : public QObject {
    Q_OBJECT
private slots:
    void initTestCase() {
        isolateTestSettings();
        QStandardPaths::setTestModeEnabled(true);
        QCoreApplication::setOrganizationName("AtPetTests");
        QCoreApplication::setApplicationName("CompanionTests");
    }
    void init() { QSettings().clear(); }
    void chatProviderValidation() {
        ChatProvider provider{"fixture", "https://example.test", "test-key"};
        QCOMPARE(provider.endpoint(), QUrl("https://example.test/v1/chat/completions"));
        provider.baseUrl = "https://example.test/custom/v2/";
        QCOMPARE(provider.endpoint(), QUrl("https://example.test/custom/v2/chat/completions"));
        provider.baseUrl = "https://example.test/v1/chat/completions/";
        QCOMPARE(provider.endpoint(), QUrl("https://example.test/v1/chat/completions"));
        for (const auto *base : {"http://example.test", "https://user@host.test",
                                 "https://example.test/?token=bad", "bad url", "file:///path"}) {
            provider.baseUrl = base;
            QVERIFY(!provider.isValid());
        }
        provider.baseUrl = "http://127.0.0.1:1234/v1";
        provider.key = "bad\r\nheader";
        QVERIFY(!provider.isValid());
        provider.key.clear();
        QVERIFY(provider.isValid());
        provider.baseUrl = "https://example.test";
        QVERIFY(!provider.isValid());
    }

    void chatFlow() {
        QTcpServer server;
        QVERIFY(server.listen(QHostAddress::LocalHost, 0));
        QList<QByteArray> requests;
        QList<QByteArray> responses;
        connect(&server, &QTcpServer::newConnection, &server, [&] {
            auto *socket = server.nextPendingConnection();
            connect(socket, &QTcpSocket::readyRead, socket, [&, socket] {
                const auto bytes = socket->peek(socket->bytesAvailable());
                const int start = bytes.indexOf("\r\n\r\n") + 4;
                if (start < 4) return;
                const int offset = bytes.toLower().indexOf("content-length:") + 15;
                const int length = bytes.mid(offset, bytes.indexOf('\r', offset) - offset).trimmed().toInt();
                if (bytes.size() < start + length) return;
                requests << socket->readAll();
                if (responses.isEmpty()) return;
                socket->write(responses.takeFirst());
                socket->disconnectFromHost();
            });
        });
        auto respond = [&](const QByteArray &status, const QByteArray &body) {
            responses << "HTTP/1.1 " + status + "\r\nContent-Type: application/json\r\nConnection: close\r\nContent-Length: "
                         + QByteArray::number(body.size()) + "\r\n\r\n" + body;
        };
        auto body = [&] {
            const auto &bytes = requests.last();
            return QJsonDocument::fromJson(bytes.mid(bytes.indexOf("\r\n\r\n") + 4)).object();
        };
        const auto first = petcatalog::bundledIds().first();
        const auto second = petcatalog::bundledIds().at(1);
        QSettings().setValue("pet/selected", first);
        const QString captureDir = qEnvironmentVariable("AT_PET_UI_CAPTURE_DIR");
        QTranslator translation;
        if (!captureDir.isEmpty() && translation.load(QCoreApplication::applicationDirPath() + "/at-pet_zh_CN.qm"))
            QCoreApplication::installTranslator(&translation);
        PetController controller;
        auto *pet = controller.visiblePets().first();
        QTest::mouseDClick(pet, Qt::LeftButton);
        auto *dialog = controller.settingsDialog_.data();
        QVERIFY(dialog);
        auto *page = dialog->findChild<ChatSettings *>();
        QVERIFY(page && page->isVisible());
        auto *pets = page->findChild<QComboBox *>("chatPet");
        auto *prompt = page->findChild<QPlainTextEdit *>("chatPrompt");
        QCOMPARE(pets->currentData().toString(), first);
        prompt->setPlainText("first-persona");
        pets->setCurrentIndex(pets->findData(second));
        prompt->setPlainText("second-persona");
        pets->setCurrentIndex(pets->findData(first));
        QCOMPARE(prompt->toPlainText(), QString("first-persona"));
        page->findChild<QLineEdit *>("chatModel")->setText("fixture");
        page->findChild<QLineEdit *>("chatBaseUrl")->setText(
            QString("http://127.0.0.1:%1/v1/").arg(server.serverPort()));
        auto *key = page->findChild<QLineEdit *>("chatKey");
        QCOMPARE(key->echoMode(), QLineEdit::Password);
        key->setText("fixture-secret");
        auto *save = page->findChild<QPushButton *>("primaryBtn");
        save->click();
        QVERIFY2(ChatProvider::load().isValid(), qPrintable(page->findChild<QLabel *>("chatSaveStatus")->text()));
        QVERIFY(!QSettings().value("chat/provider").toByteArray().contains("fixture-secret"));
        QCOMPARE(QSettings().value(chatPromptKey(second)).toString(), QString("second-persona"));
        if (!captureDir.isEmpty()) {
            QTest::qWait(100);
            QVERIFY(dialog->grab().save(QDir(captureDir).filePath("pet-chat.png")));
        }
        dialog->hide();
        QTest::mouseDClick(pet, Qt::LeftButton);
        QTest::mouseDClick(pet, Qt::LeftButton);
        QCOMPARE(pet->findChildren<PetChat *>().size(), 1);
        auto *chat = pet->findChild<PetChat *>();
        auto *input = chat->findChild<QPlainTextEdit *>("chatInput");
        auto *log = chat->findChild<QPlainTextEdit *>("chatTranscript");
        auto send = [&](const QString &text) {
            input->setPlainText(text);
            QTest::keyClick(input, Qt::Key_Return);
        };
        const auto success = R"({"choices":[{"message":{"content":"<b>private reply</b>"}}]})";
        respond("200 OK", success);
        send("hello");
        QTRY_VERIFY(log->toPlainText().contains("<b>private reply</b>"));
        QCOMPARE(requests.size(), 1);
        QVERIFY(requests.first().startsWith("POST /v1/chat/completions HTTP/"));
        QVERIFY(requests.first().toLower().contains("authorization: bearer fixture-secret"));
        QCOMPARE(body().value("model").toString(), QString("fixture"));
        const auto messages = body().value("messages").toArray();
        QCOMPARE(messages.size(), 2);
        QCOMPARE(messages.first().toObject().value("content").toString(), QString("first-persona"));
        QCOMPARE(messages.last().toObject().value("content").toString(), QString("hello"));
        QVERIFY(!QJsonDocument(controller.stateJson()).toJson().contains("private reply"));
        if (!captureDir.isEmpty()) {
            QTest::qWait(100);
            QVERIFY(chat->grab().save(QDir(captureDir).filePath("dialog.png")));
        }
        respond("401 Unauthorized", "fixture-secret");
        send("retry");
        QTRY_VERIFY(!input->isReadOnly());
        QCOMPARE(input->toPlainText(), QString("retry"));
        QVERIFY(!log->toPlainText().contains("retry"));
        respond("200 OK", success);
        send("retry");
        QTRY_VERIFY(log->toPlainText().contains("retry"));
        QCOMPARE(body().value("messages").toArray().size(), 4);
        QCOMPARE(requests.size(), 3);
        prompt->setPlainText("updated");
        save->click();
        QVERIFY(log->toPlainText().isEmpty());
        respond("200 OK", "{}");
        send("invalid");
        QTRY_VERIFY(!input->isReadOnly());
        QCOMPARE(input->toPlainText(), QString("invalid"));
        QCOMPARE(body().value("messages").toArray().size(), 2);
        send("cancel");
        QTRY_COMPARE(requests.size(), 5);
        chat->findChild<QPushButton *>("primaryBtn")->click();
        QTRY_VERIFY(!input->isReadOnly());
        QCOMPARE(input->toPlainText(), QString("cancel"));
        controller.switchPet(second);
        pet = controller.visiblePets().first();
        QTest::mouseDClick(pet, Qt::LeftButton);
        chat = pet->findChild<PetChat *>();
        QVERIFY(chat);
        input = chat->findChild<QPlainTextEdit *>("chatInput");
        send("other pet");
        QTRY_COMPARE(requests.size(), 6);
        const auto other = body().value("messages").toArray();
        QCOMPARE(other.size(), 2);
        QCOMPARE(other.first().toObject().value("content").toString(), QString("second-persona"));
        QPointer<PetChat> closing = chat;
        chat->close();
        QTRY_VERIFY(!closing);
        delete dialog;
        controller.clearPets();
    }

    void petSizePerPet() {
        PetController controller;
        controller.setFreeMovementEnabled(false);
        auto *pet = controller.visiblePets().first();
        const auto initial = pet->size();
        const auto bottom = pet->geometry().bottom();
        controller.showSettingsDialog();
        auto *dialog = controller.settingsDialog_.data();
        auto *size = dialog->findChild<QSpinBox *>("petSizePercent");
        auto *pets = dialog->findChild<QListWidget *>();
        QVERIFY(size && pets);
        QCOMPARE(size->value(), 100);
        size->setValue(150);
        QCOMPARE(pet->width(), qRound(initial.width() * 1.5));
        QCOMPARE(pet->geometry().bottom(), bottom);
        QVERIFY(pet->screen()->availableGeometry().contains(pet->geometry()));
        const auto large = pet->size();
        const QString captureDir = qEnvironmentVariable("AT_PET_UI_CAPTURE_DIR");
        if (!captureDir.isEmpty()) {
            QTest::qWait(100);
            QVERIFY(dialog->grab().save(QDir(captureDir).filePath("size.png")));
        }
        pets->setCurrentRow(1);
        QCOMPARE(size->value(), 100);
        size->setValue(75);
        QCOMPARE(pet->size(), large);
        pets->setCurrentRow(0);
        QCOMPARE(size->value(), 150);
        pet->reloadDefinition();
        QCOMPARE(pet->size(), large);
        pet->setDoNotDisturb(true);
        QVERIFY(pet->width() < large.width());
        pet->setDoNotDisturb(false);
        QCOMPARE(pet->size(), large);
        controller.switchPet("default");
        pet = controller.visiblePets().first();
        QCOMPARE(pet->size(), large);
        size->setValue(50);
        QCOMPARE(pet->width(), initial.width() / 2);
        size->setValue(100);
        QCOMPARE(pet->size(), initial);
        delete dialog;
        controller.clearPets();
    }
    void concurrentEventsUseStablePresentation() {
        PetController controller;
        const auto send = [&](const QString &id, const QString &event, const QString &text) {
            controller.onAgentEvent({{"sessionId", id}, {"event", event},
                {"agentApp", "claude-code"}, {"message", text}});
        };
        send("first", "tool_start", "first tool");
        auto pet = controller.visiblePets().first();
        const QString firstSpeech = pet->speech();
        for (int i = 0; i < 100; ++i) {
            send("second", "tool_start", "second tool");
            send("first", "tool_end", "first updated");
        }
        QCOMPARE(pet->speech(), firstSpeech);
        QCOMPARE(controller.sessions_.size(), 2);
        send("second", "permission_requested", "approval");
        QCOMPARE(pet->animation(), QString("permission"));
        controller.clearPets();
    }
    void lateEventsCannotReconnectOrRecreateEndedSessions() {
        PetController controller;
        const auto send = [&](const QString &name, const QString &client) {
            controller.onAgentEvent({{"sessionId", "same"}, {"event", name},
                {"agentApp", "claude-code"}, {"clientId", client}});
        };
        send("started", "a");
        send("started", "b");
        QCOMPARE(controller.sessions_.size(), 2);
        send("session_end", "a");
        send("tool_start", "a");
        QCOMPARE(controller.sessions_.size(), 1);
        send("session_end", "b");
        send("tool_start", "b");
        QVERIFY(controller.sessions_.isEmpty());
        QVERIFY(!controller.agentConnectivity_.snapshot().value("claudecode").toObject().value("connected").toBool());
        controller.clearPets();
    }
    void controllerFlow() {
        PetController controller;
        const auto send = [&](const QString &id, const QString &event) {
            controller.onAgentEvent({{"sessionId", id}, {"event", event}, {"agentApp", "claude-code"}, {"message", "testing"}});
        };
        send("one", "thinking");
        QCOMPARE(controller.sessions_.size(), 1);
        send("one", "done");
        QCOMPARE(controller.recentResults_.size(), 1);
        send("one", "done");
        QCOMPARE(controller.recentResults_.size(), 1);
        for (int i = 0; i < 55; ++i) send(QString::number(i), "done");
        QCOMPARE(controller.recentResults_.size(), 50);
        QCOMPARE(controller.pendingCompletions_, 56);
        QTest::qWait(1400);
        QCOMPARE(controller.pendingCompletions_, 0);
        QVERIFY(controller.visiblePets().first()->speech().contains("56"));
        controller.sessions_.clear();
        const auto key = agentAppKey(normalizeAgentApp("claude-code"));
        QSettings().setValue("agents/pet/" + key, "default");
        send("bound", "thinking");
        QVERIFY(controller.boundPetWindows_.contains(key));
        QCOMPARE(controller.boundPetWindows_.value(key)->animation(), QString("thinking"));
        QSettings().setValue("agents/pet/" + key, "../invalid");
        controller.applySessionAnimation();
        QVERIFY(controller.boundPetWindows_.isEmpty());
        controller.trackRequest("request", {{"agentApp", "Claude Code"}, {"question", "Choose?"}}, "question");
        QVERIFY(controller.urgentNotification());
        QCOMPARE(controller.stateJson().value("pendingRequests").toArray().size(), 1);
        controller.cancelAgentRequest("request");
        QVERIFY(!controller.urgentNotification());
        controller.onQuestionRequest("first", {{"agentApp", "Claude Code"}, {"question", "First?"}});
        controller.onPermissionRequest("second", {{"agentApp", "OpenCode"}, {"sessionId", "ordered"},
                                                   {"toolName", "Read"}});
        QCOMPARE(controller.activeRequestId_, QString("first"));
        QVERIFY(controller.questionDialog_ && !controller.permissionDialog_);
        controller.cancelAgentRequest("first");
        QTRY_COMPARE(controller.activeRequestId_, QString("second"));
        QVERIFY(controller.permissionDialog_ && !controller.questionDialog_);
        controller.cancelAgentRequest("second");
        QVERIFY(controller.pendingRequests_.isEmpty());
        controller.sessions_.clear();
        send("failure", "error");
        QVERIFY(controller.urgentNotification());
        const QString errorSpeech = controller.visiblePets().first()->speech();
        send("another", "done");
        QTest::qWait(1400);
        QCOMPARE(controller.visiblePets().first()->speech(), errorSpeech);
        controller.clearPets();
    }
    void builtinPetSelectionAndBinding() {
        const QString first = petcatalog::bundledIds().first();
        QSettings().setValue("pet/selected", first);
        PetController controller;
        QCOMPARE(controller.visiblePets().first()->petId(), first);
        const QString second = petcatalog::bundledIds().at(1);
        controller.switchPet(second);
        QCOMPARE(QSettings().value("pet/selected").toString(), second);
        QCOMPARE(controller.visiblePets().first()->petId(), second);
        QSettings().setValue("agents/showSubagentPets", true);
        controller.refreshAgentSessions();
        controller.onAgentEvent({{"sessionId", "builtin-subagent"}, {"event", "thinking"},
            {"agentApp", "claude-code"}, {"isSubagent", true}});
        QVERIFY(!controller.subagentPetWindows_.isEmpty());
        for (auto pet : controller.subagentPetWindows_) QCOMPARE(pet->petId(), second);
        const auto key = agentAppKey(normalizeAgentApp("claude-code"));
        QSettings().setValue("agents/pet/" + key, first);
        controller.onAgentEvent({{"sessionId", "builtin-bound"}, {"event", "thinking"}, {"agentApp", "claude-code"}});
        QCOMPARE(controller.boundPetWindows_.value(key)->petId(), first);
        QSettings().setValue("agents/showSubagentPets", false);
        controller.refreshAgentSessions();
        QSettings().remove("agents/pet/" + key);
        controller.summonAll();
        QSet<QString> summoned;
        for (auto pet : controller.visiblePets()) summoned.insert(pet->petId());
        QVERIFY(summoned.contains("default"));
        for (const QString &id : petcatalog::bundledIds()) QVERIFY(summoned.contains(id));
        for (const QString &id : petcatalog::bundledIds()) controller.deletePet(id);
        QCOMPARE(controller.visiblePets().size(), summoned.size());
        controller.clearPets();
    }
    void settingsAndPersonality() {
        QSettings().setValue("pets/personality/default", "quiet");
        QSettings().setValue("agents/allowPermissionForwarding", false);
        SettingsDialog dialog;
        auto *personality = dialog.findChild<QComboBox *>("personalityCombo");
        QVERIFY(personality);
        QCOMPARE(personality->currentData().toString(), QString("quiet"));
        QVERIFY(!dialog.findChild<QCheckBox *>("permissionForwardingCheck")->isChecked());
        dialog.setTasks({{"recentResults", QJsonArray{QJsonObject{{"animation", "error"}, {"message", "<b>literal</b>"}}}}});
        auto *table = dialog.findChild<QTableWidget *>("tasksTable");
        QCOMPARE(table->rowCount(), 1);
        QCOMPARE(table->item(0, 3)->text(), QString("<b>literal</b>"));
        dialog.show();
        dialog.showTasks();
        QTest::qWait(50);
        QVERIFY(table->isVisible());
    }
    void localApiAuthenticationSettingAppliesOnRestart() {
        const QString captureDir = qEnvironmentVariable("AT_PET_UI_CAPTURE_DIR");
        if (!captureDir.isEmpty()) QSettings().setValue("ui/language", "zh_CN");
        QTcpServer probe;
        QVERIFY(probe.listen(QHostAddress::LocalHost, 0));
        const quint16 port = probe.serverPort();
        probe.close();
        QSettings().setValue("api/port", port);

        QTimer closeMessages;
        connect(&closeMessages, &QTimer::timeout, this, [] {
            if (auto *message = qobject_cast<QMessageBox *>(QApplication::activeModalWidget()))
                message->accept();
        });
        closeMessages.start(10);
        for (bool required : {true, false}) {
            PetController controller;
            QCOMPARE(controller.api_->authenticationRequired(), required);
            QVERIFY(controller.api_->port() != 0);
            controller.showSettingsDialog();
            auto *dialog = controller.settingsDialog_.data();
            auto *check = dialog->findChild<QCheckBox *>("apiAuthenticationCheck");
            QVERIFY(check);
            QCOMPARE(check->isChecked(), required);
            if (required && !captureDir.isEmpty()) {
                dialog->findChild<QTabWidget *>()->setCurrentIndex(2);
                QTest::qWait(100);
                QVERIFY(dialog->grab().save(QDir(captureDir).filePath("security-options.png")));
            }
            check->setChecked(!required);
            QVERIFY(QMetaObject::invokeMethod(dialog, "onSaveGeneralSettings"));
            QCOMPARE(QSettings().value("api/authenticationRequired").toBool(), !required);
            QCOMPARE(controller.api_->authenticationRequired(), required);
            delete dialog;
            controller.clearPets();
        }
        PetController restarted;
        QVERIFY(restarted.api_->authenticationRequired());
        QVERIFY(restarted.api_->port() != 0);
        restarted.clearPets();
    }
};
QTEST_MAIN(CompanionTest)
