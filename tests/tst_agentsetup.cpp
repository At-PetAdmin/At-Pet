#include "agentdiscovery.h"
#include "agentsetup.h"
#include "agentregistry.h"
#include "settingsdialog.h"
#include "tokensdialog.h"
#include "updateswidget.h"
#include "testsettings.h"

#include <QApplication>
#include <QCheckBox>
#include <QComboBox>
#include <QFile>
#include <QFontDatabase>
#include <QImageReader>
#include <QJsonDocument>
#include <QLabel>
#include <QLibraryInfo>
#include <QLineEdit>
#include <QMessageBox>
#include <QNetworkAccessManager>
#include <QNetworkReply>
#include <QPlainTextEdit>
#include <QProcess>
#include <QProcessEnvironment>
#include <QPushButton>
#include <QScopeGuard>
#include <QSignalSpy>
#include <QStandardPaths>
#include <QSysInfo>
#include <QTabWidget>
#include <QTemporaryDir>
#include <QTranslator>
#include <QTimer>
#include <cstdio>

#ifdef Q_OS_WIN
#include <qt_windows.h>
#include <shlobj.h>
#endif

namespace {
QByteArray read(const QString &path) { QFile f(path); if (!f.open(QIODevice::ReadOnly)) return {}; return f.readAll(); }
bool write(const QString &path, const QByteArray &data) {
    QDir().mkpath(QFileInfo(path).absolutePath());
    QFile f(path); return f.open(QIODevice::WriteOnly) && f.write(data) == data.size();
}
QJsonObject release(const QString &tag, bool preview = false, bool draft = false) {
    return {{"tag_name", tag}, {"prerelease", preview}, {"draft", draft},
        {"html_url", "https://github.com/At-PetAdmin/At-Pet/releases/tag/" + tag}};
}

class ReleaseReply : public QNetworkReply {
public:
    ReleaseReply(const QNetworkRequest &request, QByteArray data, bool error, QObject *parent)
        : QNetworkReply(parent), data_(std::move(data)) {
        setRequest(request); setUrl(request.url()); open(QIODevice::ReadOnly);
        if (error) setError(QNetworkReply::ContentAccessDenied, "Rate limit exceeded");
        QTimer::singleShot(0, this, [this] { setFinished(true); emit readyRead(); emit finished(); });
    }
    void abort() override {}
    qint64 bytesAvailable() const override { return data_.size() - offset_ + QNetworkReply::bytesAvailable(); }
protected:
    qint64 readData(char *buffer, qint64 maxSize) override {
        const auto count = qMin(maxSize, qint64(data_.size()) - offset_);
        if (count <= 0) return -1;
        memcpy(buffer, data_.constData() + offset_, size_t(count)); offset_ += count; return count;
    }
private:
    QByteArray data_;
    qint64 offset_ = 0;
};
class ReleaseNetwork : public QNetworkAccessManager {
public:
    QList<QByteArray> pages;
    QList<QUrl> requests;
    bool fail = false;
protected:
    QNetworkReply *createRequest(Operation, const QNetworkRequest &request, QIODevice *) override {
        requests << request.url();
        return new ReleaseReply(request, pages.isEmpty() ? QByteArray("[]") : pages.takeFirst(), fail, this);
    }
};
}

class AgentSetupTest final : public QObject {
    Q_OBJECT
private slots:
    void initTestCase() { isolateTestSettings(); QStandardPaths::setTestModeEnabled(true); }
    void init() { QSettings().clear(); }

    void preservesExistingHooksAndSettingsAndIsIdempotent() {
        QTemporaryDir dir;
        QVERIFY(dir.isValid());
        const QString path = agentsetup::configPath("claudecode", dir.path());
        const QByteArray original = R"({"theme":"dark","hooks":{"Stop":[{"matcher":"*","hooks":[{"type":"command","command":"echo user-hook"}]}],"CustomEvent":[{"anything":true}]}})";
        QVERIFY(write(path, original));
        const auto result = agentsetup::configure("claudecode", dir.path(), dir.filePath("runtime with spaces"), 9234);
        QVERIFY2(result.ok, qPrintable(result.error));
        QVERIFY(!result.backup.isEmpty());
        QCOMPARE(read(result.backup), original);
        auto config = QJsonDocument::fromJson(read(path)).object();
        QCOMPARE(config.value("theme").toString(), "dark");
        const auto hooks = config.value("hooks").toObject();
        QCOMPARE(hooks.value("Stop").toArray().size(), 2);
        QVERIFY(hooks.contains("CustomEvent"));
        const auto before = read(path);
        const auto second = agentsetup::configure("claudecode", dir.path(), dir.filePath("runtime with spaces"), 9234);
        QVERIFY(second.ok);
        QVERIFY(!second.changed);
        QVERIFY(second.backup.isEmpty());
        QCOMPARE(read(path), before);
        const QString launcher = dir.filePath("runtime with spaces/agent-bridge/at-pet-claude-code.mjs");
        QVERIFY(read(launcher).contains("9234"));
        QVERIFY(!read(path).contains("Bearer"));
        QVERIFY(QFile::exists(dir.filePath("runtime with spaces/agent-bridge/client-auth.mjs")));
        QVERIFY(QFile::exists(dir.filePath("runtime with spaces/agent-bridge/profiles/_claude-hook-family.json")));
        // Run the real installed launcher with harmless unmapped input. It must return even
        // when At-Pet is unavailable, and paths with spaces must work.
        const QString node = QStandardPaths::findExecutable("node");
        if (!node.isEmpty()) {
            QProcess process;
            process.start(node, {launcher});
            QVERIFY(process.waitForStarted());
            process.write("{}\n"); process.closeWriteChannel();
            QVERIFY(process.waitForFinished(10000));
            QCOMPARE(process.exitCode(), 0);
            QVERIFY2(process.readAllStandardError().isEmpty(), "Installed bridge failed");
        }
    }

    void rejectsMalformedConfigurationWithoutChangingIt_data() {
        QTest::addColumn<QByteArray>("input");
        QTest::newRow("broken JSON") << QByteArray("{broken");
        QTest::newRow("array root") << QByteArray("[]");
        QTest::newRow("bad hooks") << QByteArray("{\"hooks\":[]}");
        QTest::newRow("bad event") << QByteArray("{\"hooks\":{\"Stop\":{}}}");
    }
    void rejectsMalformedConfigurationWithoutChangingIt() {
        QFETCH(QByteArray, input);
        QTemporaryDir dir;
        const auto path = agentsetup::configPath("openaicodex", dir.path());
        QVERIFY(write(path, input));
        const auto result = agentsetup::configure("openaicodex", dir.path(), dir.filePath("runtime"), 8765);
        QVERIFY(!result.ok);
        QCOMPARE(read(path), input);
        QVERIFY(!QDir(dir.filePath("runtime")).exists());
    }

    void installsEachSupportedAgentAndUpdatesPortWithoutDuplicateHooks() {
        QTemporaryDir dir;
        for (const auto &agent : agentDefinitions()) {
            if (!agentsetup::canConfigure(agent.key)) continue;
            const auto first = agentsetup::configure(agent.key, dir.path(), dir.filePath("runtime"), 8765);
            QVERIFY2(first.ok, qPrintable(agent.key + ": " + first.error));
            const auto second = agentsetup::configure(agent.key, dir.path(), dir.filePath("runtime"), 9123);
            QVERIFY(second.ok);
            if (agent.key == "opencode" || agent.key == "mimocode" || agent.key == "xiaomimimoagent") {
                QVERIFY(read(first.path).contains("9123"));
                const QString auth = agent.key == "mimocode" ? "at-pet-client-auth.mjs" : "client-auth.mjs";
                QVERIFY(QFile::exists(QFileInfo(first.path).dir().filePath(auth)));
            } else {
                const auto hooks = QJsonDocument::fromJson(read(first.path)).object().value("hooks").toObject();
                QCOMPARE(hooks.value("Stop").toArray().size(), 1);
            }
        }
        QVERIFY(!agentsetup::configure("antigravity", dir.path(), dir.filePath("runtime"), 8765).ok);
    }

    void organizationGuidesUseDedicatedRepositories() {
        QVERIFY(agentsetup::guideUrl("openaicodex").toString().contains("At-PetAdmin/codex-at-pet"));
        QVERIFY(agentsetup::guideText("openaicodex").contains("codex plugin add codex-at-pet@at-pet-local"));
        QVERIFY(agentsetup::guideUrl("deepseekharness").toString().contains("At-PetAdmin/dsh_at-pet"));
        QVERIFY(agentsetup::guideText("deepseekharness").contains("install_bundle"));
        QVERIFY(agentsetup::guideUrl("githubcopilot").toString().contains("At-PetAdmin/github-copilot_at-pet"));
    }

    void releaseSelectionSeparatesChannelsAndComparesVersions() {
        const QJsonArray releases{release("v1.3.4-beta2", true), release("v1.3.3"), release("v1.3.4-beta10", true),
            release("v9.0.0", false, true), release("v1.3.4beta1", true), release("nightly", true)};
        QCOMPARE(updates::latestRelease(releases, false).value("tag_name").toString(), "v1.3.3");
        QCOMPARE(updates::latestRelease(releases, true).value("tag_name").toString(), "v1.3.4-beta10");
        QVERIFY(updates::compareVersions("v1.3.4", "1.3.4-beta10") > 0);
        QVERIFY(updates::compareVersions("v1.3.4-beta10", "1.3.4-beta2") > 0);
        QVERIFY(updates::compareVersions("v1.3.4-beta1", "1.3.3") > 0);
        const QJsonArray candidates{release("v1.4.0-beta5", true), release("v1.4.0-beta-rc1", true)};
        QCOMPARE(updates::latestRelease(candidates, true).value("tag_name").toString(), "v1.4.0-beta-rc1");
        QVERIFY(updates::compareVersions("v1.4.0-beta-rc2", "1.4.0-beta-rc1") > 0);
        QVERIFY(updates::compareVersions("v1.4.0-rc1", "1.4.0-beta-rc2") > 0);
        QVERIFY(updates::compareVersions("v1.4.0", "1.4.0-rc1") > 0);
        QVERIFY(updates::latestRelease({release("v1.4.0-beta-rc1")}, false).isEmpty());
        QVERIFY(updates::latestRelease({release("v1.3.4beta1")}, false).isEmpty());
    }

    void downloadsOnlyMatchingArchitectureAndOfficialAssets() {
        auto item = release("v1.3.4");
        const QString url = "https://github.com/At-PetAdmin/At-Pet/releases/download/v1.3.4/At-Pet-windows-arm64.zip";
        item.insert("assets", QJsonArray{QJsonObject{{"name", "At-Pet-windows-arm64.zip.sha256"}, {"browser_download_url", "https://other.test/a"}},
            QJsonObject{{"name", "At-Pet-windows-arm64.zip"}, {"browser_download_url", url}}});
        QCOMPARE(updates::assetUrl(item, "arm64"), QUrl(url));
        QVERIFY(updates::assetUrl(item, "amd64").isEmpty());
        QVERIFY(updates::assetUrl(item, "arm").isEmpty());
    }

    void discoversUserGlobalInstallationsWithoutAProductList() {
        QTemporaryDir home;
        QTemporaryDir outside;
        QVERIFY(home.isValid() && outside.isValid());
        QProcessEnvironment environment;
        environment.insert("PNPM_HOME", home.filePath("custom pnpm"));
        environment.insert("UV_TOOL_DIR", home.filePath("python tools"));
        environment.insert("PATH", outside.path());
        environment.insert("BUN_INSTALL", outside.path());
        QVERIFY(write(home.filePath(".npmrc"), "prefix=\"${HOME}/custom npm\"\n"));
        const auto package = [&](const QString &directory, const QByteArray &manifest) {
            return write(home.filePath(directory + "/package.json"), manifest) &&
                write(home.filePath(directory + "/cli.js"), "throw new Error('scan must not execute this entry point');\n");
        };
        QVERIFY(package("custom npm/node_modules/@demo/aurora",
                        R"({"name":"@demo/aurora","description":"An IDE-independent AI coding agent","bin":{"aurora":"cli.js"}})"));
        QVERIFY(package("custom npm/node_modules/ssh-agent",
                        R"({"name":"ssh-agent","description":"An SSH credential agent","bin":"cli.js"})"));
        QVERIFY(package("custom npm/node_modules/tokens-cli",
                        R"({"name":"tokens-cli","description":"A CLI tool and visualization dashboard for tracking AI coding assistant token usage and costs","bin":{"tokens":"cli.js"}})"));
        QVERIFY(package("custom npm/node_modules/broken-ai-agent",
                        R"({"name":"broken-ai-agent","bin":"removed.js"})"));
        QVERIFY(package("custom pnpm/global/v11/group-a/node_modules/@demo/nebula",
                        R"({"name":"@demo/nebula","keywords":["coding-agent"],"bin":"cli.js"})"));
        QVERIFY(package("project/node_modules/project-only-ai-agent",
                        R"({"name":"project-only-ai-agent","bin":"cli.js"})"));
        QVERIFY(write(home.filePath(".claude/settings.json"), "{}"));

#ifdef Q_OS_WIN
        const QString known = home.filePath(".local/bin/qoder-cn.exe");
        const QString python = home.filePath("python tools/fixture-chat/Scripts/fixture.exe");
        const QString external = outside.filePath("opencode.exe");
        const QString ownHome = home.filePath(".lunar/bin/lunar-code-agent.exe");
#else
        const QString known = home.filePath(".local/bin/qoder-cn");
        const QString python = home.filePath("python tools/fixture-chat/bin/fixture");
        const QString external = outside.filePath("opencode");
        const QString ownHome = home.filePath(".lunar/bin/lunar-code-agent");
#endif
        QVERIFY(write(known, {}));
        QVERIFY(write(python, {}));
        QVERIFY(write(external, {}));
        QVERIFY(write(ownHome, {}));
        const auto outsidePackage = outside.filePath("install/global/node_modules/outside-ai-agent");
        QVERIFY(write(QDir(outsidePackage).filePath("package.json"), R"({"name":"outside-ai-agent","bin":"cli.js"})"));
        QVERIFY(write(QDir(outsidePackage).filePath("cli.js"), {}));
#ifndef Q_OS_WIN
        QVERIFY(QFile::setPermissions(known, QFileDevice::ReadOwner | QFileDevice::ExeOwner));
        QVERIFY(QFile::setPermissions(python, QFileDevice::ReadOwner | QFileDevice::ExeOwner));
        QVERIFY(QFile::setPermissions(external, QFileDevice::ReadOwner | QFileDevice::ExeOwner));
        QVERIFY(QFile::setPermissions(ownHome, QFileDevice::ReadOwner | QFileDevice::ExeOwner));
        QVERIFY(QFile::link(external, home.filePath(".local/bin/opencode")));
#endif
        QVERIFY(write(home.filePath("python tools/fixture-chat/uv-receipt.toml"), "[tool]\n"));
        QVERIFY(write(home.filePath("python tools/fixture-chat/Lib/site-packages/fixture_chat-1.0.dist-info/METADATA"),
                      "Name: fixture-chat\nSummary: An AI coding assistant\n"));

        const auto result = agentdiscovery::scanUserInstallations(home.path(), environment);
        QVERIFY(result.known == QSet<QString>{QStringLiteral("qodercn")});
        QCOMPARE(result.external.size(), 4);
        QCOMPARE(result.external.value("aurora"), QString("@demo/aurora"));
        QCOMPARE(result.external.value("nebula"), QString("@demo/nebula"));
        QCOMPARE(result.external.value("fixture"), QString("fixture-chat"));
        QCOMPARE(result.external.value("lunarcodeagent"), QString("lunar-code-agent"));
    }

#ifdef Q_OS_WIN
    void followsValidDesktopTargetsAcrossDirectories() {
        QTemporaryDir desktop;
        QTemporaryDir applications;
        QVERIFY(desktop.isValid() && applications.isValid());
        const HRESULT initialization = CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
        QVERIFY(SUCCEEDED(initialization) || initialization == RPC_E_CHANGED_MODE);
        const auto uninitialize = qScopeGuard([&] { if (SUCCEEDED(initialization)) CoUninitialize(); });
        const auto shortcut = [&](const QString &name, const QString &target) {
            IShellLinkW *link = nullptr;
            if (FAILED(CoCreateInstance(CLSID_ShellLink, nullptr, CLSCTX_INPROC_SERVER,
                                        IID_IShellLinkW, reinterpret_cast<void **>(&link)))) return false;
            const auto releaseLink = qScopeGuard([&] { link->Release(); });
            const auto dst = QDir::toNativeSeparators(target).toStdWString();
            if (FAILED(link->SetPath(dst.c_str()))) return false;
            IPersistFile *persist = nullptr;
            if (FAILED(link->QueryInterface(IID_IPersistFile, reinterpret_cast<void **>(&persist)))) return false;
            const auto releaseFile = qScopeGuard([&] { persist->Release(); });
            const auto location = QDir::toNativeSeparators(desktop.filePath(name + ".lnk")).toStdWString();
            return SUCCEEDED(persist->Save(location.c_str(), TRUE));
        };
        const QString qoder = applications.filePath("Qoder Launcher.exe");
        const QString qoderCn = applications.filePath("Qoder CN Launcher.exe");
        const QString workBuddy = applications.filePath("WorkBuddy.exe");
        const QString workBuddyAi = applications.filePath("WorkBuddy AI.exe");
        const QString unknown = applications.filePath("Nebula AI Agent.exe");
        const QString stale = applications.filePath("opencode.exe");
        QVERIFY(write(qoder, {}));
        QVERIFY(write(qoderCn, {}));
        QVERIFY(write(workBuddy, {}));
        QVERIFY(write(workBuddyAi, {}));
        QVERIFY(write(unknown, {}));
        QVERIFY(write(stale, {}));
        QVERIFY(shortcut("Qoder", qoder));
        QVERIFY(shortcut("Claude Code", qoder)); // The target determines identity.
        QVERIFY(shortcut("Qoder CN", qoderCn));
        QVERIFY(shortcut("WorkBuddy", workBuddy));
        QVERIFY(shortcut("WorkBuddy AI", workBuddyAi));
        QVERIFY(shortcut("Nebula", unknown));
        QVERIFY(shortcut("OpenCode", stale));
        QVERIFY(QFile::remove(stale));
        QVERIFY(write(desktop.filePath("Grok Build.url"), "[InternetShortcut]\nURL=https://example.invalid/\n"));

        agentdiscovery::Result result;
        agentdiscovery::addDesktopShortcuts({desktop.path()}, result);
        QCOMPARE(result.known, (QSet<QString>{"qoder", "qodercn", "workbuddy"}));
        QCOMPARE(result.workBuddyEditions, (QSet<QString>{"workbuddy", "workbuddyai"}));
        QCOMPARE(result.external.value("nebulaaiagent"), QString("Nebula AI Agent"));
        QCOMPARE(result.external.size(), 1);
    }
#endif

    void searchKeepsSelectionAndUpdatesPageExists() {
        QTemporaryDir commands;
        QVERIFY(commands.isValid());
        for (const QString &command : {"codex", "claude", "grok", "mimo", "mimoagent", "qoder", "qoder-cn", "trae", "trae-cn", "workbuddy", "workbuddy-ai"}) {
#ifdef Q_OS_WIN
            QVERIFY(write(commands.filePath(command + ".exe"), {}));
#else
            const QString path = commands.filePath(command);
            QVERIFY(write(path, {}));
            QVERIFY(QFile::setPermissions(path, QFileDevice::ReadOwner | QFileDevice::ExeOwner));
#endif
        }
        QProcessEnvironment environment;
        environment.insert("PATH", commands.path());
        environment.insert("npm_config_prefix", commands.path());
        const auto externalAgent = commands.filePath("node_modules/@demo/atlas");
        QVERIFY(write(QDir(externalAgent).filePath("package.json"),
                      R"({"name":"@demo/atlas","description":"AI coding agent","bin":{"atlas":"cli.js"}})"));
        const QString installedAgentFile = QDir(externalAgent).filePath("cli.js");
        QVERIFY(write(installedAgentFile, {}));
        SettingsDialog dialog(nullptr, [home = commands.path(), environment] {
            auto result = agentdiscovery::scanUserInstallations(home, environment);
            result.external.insert("protectedagent", "Protected Agent");
            result.inaccessibleDesktop.insert("protectedagent");
            return result;
        });
        const auto search = dialog.findChild<QLineEdit *>("agentSearch");
        const auto codex = dialog.findChild<QCheckBox *>("agentEnabled_openaicodex");
        const auto claude = dialog.findChild<QCheckBox *>("agentEnabled_claudecode");
        const auto scan = dialog.findChild<QPushButton *>("scanLocalAgents");
        const auto qoder = dialog.findChild<QCheckBox *>("agentEnabled_qoder");
        const auto qoderCn = dialog.findChild<QCheckBox *>("agentEnabled_qodercn");
        const auto trae = dialog.findChild<QCheckBox *>("agentEnabled_trae");
        const auto workBuddy = dialog.findChild<QCheckBox *>("agentEnabled_workbuddy");
        const auto empty = dialog.findChild<QLabel *>("agentSearchEmpty");
        const auto gateway = dialog.findChild<QCheckBox *>("agentGatewayCheck");
        QVERIFY(search && codex && claude && scan && qoder && qoderCn && trae && workBuddy && empty && gateway);
        QVERIFY(codex->parentWidget()->isHidden());
        scan->click();
        QTRY_VERIFY(scan->isEnabled());
        QVERIFY(!codex->parentWidget()->isHidden());
        QVERIFY(!qoder->parentWidget()->isHidden());
        QVERIFY(!qoderCn->parentWidget()->isHidden());
        QVERIFY(qoder->text().contains("International"));
        QVERIFY(qoderCn->text().contains("China"));
        QVERIFY(!trae->parentWidget()->isHidden());
        QVERIFY(trae->text().contains("International") && trae->text().contains("China"));
        QCOMPARE(workBuddy->text(), QString("WorkBuddy / WorkBuddy AI"));
        QVERIFY(!dialog.findChild<QWidget *>("externalAgent_workbuddyai"));
        search->setText("WorkBuddy AI");
        QVERIFY(!workBuddy->parentWidget()->isHidden());
        QVERIFY(qoder->parentWidget()->isHidden());
        search->setText("Qoder CN");
        QVERIFY(qoder->parentWidget()->isHidden());
        QVERIFY(!qoderCn->parentWidget()->isHidden());
        search->setText("no-matching-agent");
        QVERIFY(!empty->isHidden());
        search->clear();
        QVERIFY(empty->isHidden());
        for (const QString &key : {"grokbuild", "mimocode", "xiaomimimoagent"}) {
            const auto installed = dialog.findChild<QCheckBox *>("agentEnabled_" + key);
            QVERIFY(installed && !installed->parentWidget()->isHidden());
        }
        QVERIFY(!dialog.findChild<QCheckBox *>("agentEnabled_cursor"));
        const auto atlas = dialog.findChild<QWidget *>("externalAgent_atlas");
        QVERIFY(atlas && !atlas->isHidden());
        const auto restricted = dialog.findChild<QWidget *>("externalAgent_protectedagent");
        QVERIFY(restricted && !restricted->isHidden());
        QCOMPARE(restricted->findChild<QLabel *>("externalAgentDescription")->text(),
                 QString("Desktop shortcut found · Cannot read target"));
        QVERIFY(gateway->isChecked());
        QSignalSpy gatewayChanges(&dialog, &SettingsDialog::agentGatewayToggled);
        gateway->click();
        QCOMPARE(gatewayChanges.size(), 1);
        SettingsDialog reopened;
        QVERIFY(!reopened.findChild<QCheckBox *>("agentGatewayCheck")->isChecked());
        const bool selected = claude->isChecked();
        search->setText("codex");
        QVERIFY(!codex->parentWidget()->isHidden());
        QVERIFY(claude->parentWidget()->isHidden());
        QVERIFY(atlas->isHidden());
        QCOMPARE(claude->isChecked(), selected);
        search->clear();
        QVERIFY(!claude->parentWidget()->isHidden());
        QVERIFY(!atlas->isHidden());
        QVERIFY(QFile::remove(installedAgentFile));
        scan->click();
        QTRY_VERIFY(scan->isEnabled());
        QVERIFY(!dialog.findChild<QWidget *>("externalAgent_atlas"));
        QVERIFY(dialog.findChild<UpdatesWidget *>());
        QVERIFY(dialog.findChild<QPushButton *>("checkUpdatesButton")->isEnabled());
    }

    void tokensCommandsUseInstalledCliAndRequireUploadConfirmation() {
        QTemporaryDir bin;
        QVERIFY(bin.isValid());
        const auto path = qgetenv("PATH");
        const auto appData = qgetenv("APPDATA");
        const auto restore = qScopeGuard([&] {
            qputenv("PATH", path);
            if (appData.isNull()) qunsetenv("APPDATA");
            else qputenv("APPDATA", appData);
        });
        const QStringList testPath{bin.path(), QCoreApplication::applicationDirPath(),
                                  QLibraryInfo::path(QLibraryInfo::BinariesPath)};
        qputenv("PATH", testPath.join(QDir::listSeparator()).toLocal8Bit());
        qputenv("APPDATA", bin.path().toLocal8Bit());
        TokensDialog dialog;
        auto *login = dialog.findChild<QPushButton *>("tokensLogin");
        auto *preview = dialog.findChild<QPushButton *>("tokensPreview");
        auto *upload = dialog.findChild<QPushButton *>("tokensUpload");
        auto *output = dialog.findChild<QPlainTextEdit *>("tokensOutput");
        auto *status = dialog.findChild<QLabel *>("tokensStatus");
        auto *refresh = dialog.findChild<QPushButton *>("tokensDetect");
        QVERIFY(login && preview && upload && output && status && refresh);
        QVERIFY(!preview->isEnabled());
#ifdef Q_OS_WIN
        const QString architecture = QSysInfo::currentCpuArchitecture() == "arm64" ? "arm64" : "x64";
        const auto cli = bin.filePath("npm/node_modules/tokens-cli/node_modules/tokens-cli-win32-" +
                                      architecture + "-msvc/bin/tokens.exe");
        QVERIFY(QDir().mkpath(QFileInfo(cli).absolutePath()));
#else
        const auto cli = bin.filePath("tokens");
#endif
        QVERIFY(QFile::copy(QCoreApplication::applicationFilePath(), cli));
        refresh->click();
        QVERIFY(preview->isEnabled());
        login->click();
        QTRY_VERIFY(login->isEnabled());
        QCOMPARE(output->toPlainText().trimmed(), QString("login"));
        preview->click();
        QTRY_VERIFY(preview->isEnabled());
        QCOMPARE(output->toPlainText().trimmed(), QString("submit --dry-run"));

        QTimer::singleShot(0, &dialog, [] {
            if (auto *confirm = qobject_cast<QMessageBox *>(QApplication::activeModalWidget()))
                confirm->button(QMessageBox::Cancel)->click();
        });
        upload->click();
        QCOMPARE(output->toPlainText().trimmed(), QString("submit --dry-run"));
        QTimer::singleShot(0, &dialog, [] {
            if (auto *confirm = qobject_cast<QMessageBox *>(QApplication::activeModalWidget()))
                for (auto *button : confirm->buttons())
                    if (confirm->buttonRole(button) == QMessageBox::AcceptRole) button->click();
        });
        upload->click();
        QTRY_VERIFY(upload->isEnabled());
        QCOMPARE(output->toPlainText().trimmed(), QString("submit"));
        QCOMPARE(status->text(), QString("Command failed. See the output below."));
    }

    void optionalVisualAndLiveUpdateCheck() {
        const QString folder = qEnvironmentVariable("AT_PET_UI_CAPTURE_DIR");
        if (folder.isEmpty()) QSKIP("Set AT_PET_UI_CAPTURE_DIR for manual visual and live-network verification.");
        QFontDatabase::addApplicationFont("C:/Windows/Fonts/msyh.ttc");
        QFontDatabase::addApplicationFont("C:/Windows/Fonts/segoeui.ttf");
        QVERIFY(!QImage(":/integrations/check-light.xpm").isNull());
        QTranslator translator;
        QVERIFY(translator.load(qEnvironmentVariable("AT_PET_TRANSLATION")));
        qApp->installTranslator(&translator);
        QSettings().setValue("ui/theme", "light");
        const auto installedAgents = [] {
            agentdiscovery::Result result;
            result.known = {"qoder", "qodercn", "workbuddy"};
            result.workBuddyEditions = {"workbuddy", "workbuddyai"};
            return result;
        };
        SettingsDialog dialog(nullptr, installedAgents);
        auto *tabs = dialog.findChild<QTabWidget *>();
        tabs->setCurrentIndex(1);
        dialog.show();
        QTRY_VERIFY(dialog.findChild<QPushButton *>("scanLocalAgents")->isEnabled());
        dialog.findChild<QLineEdit *>("agentSearch")->setText("Qoder");
        QCoreApplication::processEvents();
        QVERIFY(dialog.grab().save(QDir(folder).filePath("agent-setup-light.png")));
        tabs->setCurrentIndex(4);
        dialog.findChild<QPushButton *>("checkUpdatesButton")->click();
        QTRY_VERIFY_WITH_TIMEOUT(dialog.findChild<QPushButton *>("checkUpdatesButton")->isEnabled(), 45000);
        qInfo().noquote() << "Live GitHub update result:" << dialog.findChild<QLabel *>("updateStatus")->text()
            << dialog.findChild<QLabel *>("updateStatus")->toolTip();
        QVERIFY(dialog.grab().save(QDir(folder).filePath("updates-light.png")));
        QSettings().setValue("ui/theme", "dark");
        SettingsDialog dark(nullptr, installedAgents);
        dark.findChild<QTabWidget *>()->setCurrentIndex(1);
        dark.show();
        QTRY_VERIFY(dark.findChild<QPushButton *>("scanLocalAgents")->isEnabled());
        dark.findChild<QLineEdit *>("agentSearch")->setText("Qoder");
        QCoreApplication::processEvents();
        QVERIFY(dark.grab().save(QDir(folder).filePath("agent-setup-dark.png")));
        dark.findChild<QLineEdit *>("agentSearch")->setText("WorkBuddy AI");
        QCoreApplication::processEvents();
        QVERIFY(dark.grab().save(QDir(folder).filePath("workbuddy-dark.png")));
        TokensDialog tokens(&dark);
        tokens.show();
        QVERIFY(tokens.grab().save(QDir(folder).filePath("tokens-usage-dark.png")));
        qApp->removeTranslator(&translator);
    }

    void updateUiHandlesPaginationChannelChangesAndNetworkRecovery() {
        ReleaseNetwork network;
        QJsonArray fullPage;
        for (int i = 0; i < 100; ++i) fullPage.append(release("v1.0.0"));
        auto latest = release("v1.3.4-beta10", true);
        latest.insert("body", "Beta notes from GitHub");
        latest.insert("assets", QJsonArray{QJsonObject{{"name", "At-Pet-windows-amd64.zip"},
            {"browser_download_url", "https://github.com/At-PetAdmin/At-Pet/releases/download/v1.3.4-beta10/At-Pet-windows-amd64.zip"}}});
        network.pages = {QJsonDocument(fullPage).toJson(), QJsonDocument(QJsonArray{release("v1.3.3"), latest}).toJson()};
        UpdatesWidget widget(nullptr, &network);
        auto *button = widget.findChild<QPushButton *>("checkUpdatesButton");
        button->click();
        QVERIFY(!button->isEnabled());
        QTRY_VERIFY(button->isEnabled());
        QCOMPARE(network.requests.size(), 2);
        QVERIFY(network.requests.last().query().contains("page=2"));
        auto *channel = widget.findChild<QComboBox *>("updateChannel");
        channel->setCurrentIndex(1);
        QCOMPARE(widget.findChild<QPlainTextEdit *>()->toPlainText(), "Beta notes from GitHub");
        QVERIFY(widget.findChild<QLabel *>("updateStatus")->text().contains("v1.3.4-beta10"));
        channel->setCurrentIndex(0);
        QVERIFY(widget.findChild<QLabel *>("updateStatus")->text().contains("v1.3.3"));
        network.fail = true;
        button->click();
        QTRY_VERIFY(button->isEnabled());
        QVERIFY(widget.findChild<QLabel *>("updateStatus")->text().contains("Could not check updates"));
        QVERIFY(!widget.findChild<QPushButton *>("primaryBtn")->isEnabled());
        network.fail = false;
        network.pages = {QByteArray("invalid JSON")};
        button->click(); QTRY_VERIFY(button->isEnabled());
        QVERIFY(widget.findChild<QLabel *>("updateStatus")->text().contains("Invalid release response"));
        network.pages = {QJsonDocument(QJsonArray{release("v1.3.4")}).toJson()};
        button->click(); QTRY_VERIFY(button->isEnabled());
        QVERIFY(widget.findChild<QLabel *>("updateStatus")->text().contains("v1.3.4"));
    }
};

int main(int argc, char **argv) {
    if (QFileInfo(QString::fromLocal8Bit(argv[0])).completeBaseName() == "tokens") {
        QStringList arguments;
        for (int i = 1; i < argc; ++i) arguments << QString::fromUtf8(argv[i]);
        std::puts(qPrintable(arguments.join(' ')));
        return arguments == QStringList{"submit"} ? 1 : 0;
    }
    QApplication app(argc, argv);
    AgentSetupTest test;
    return QTest::qExec(&test, argc, argv);
}
#include "tst_agentsetup.moc"
