#include "tokensdialog.h"

#include <QApplication>
#include <QClipboard>
#include <QDesktopServices>
#include <QDialogButtonBox>
#include <QDir>
#include <QFileInfo>
#include <QHBoxLayout>
#include <QLabel>
#include <QMessageBox>
#include <QPlainTextEdit>
#include <QPushButton>
#include <QScrollBar>
#include <QStandardPaths>
#include <QSysInfo>
#include <QUrl>
#include <QVBoxLayout>

namespace {
const QString installCommand = QStringLiteral("npm install -g tokens-cli");

QString findTokensProgram() {
#ifdef Q_OS_WIN
    const QString standalone = QStandardPaths::findExecutable("tokens.exe");
    if (!standalone.isEmpty()) return standalone;

    // On Windows npm exposes a .cmd shim. Run the packaged binary directly so
    // QProcess can track it and capture its output without launching a shell.
    QStringList prefixes;
    const QString shim = QStandardPaths::findExecutable("tokens.cmd");
    if (!shim.isEmpty()) prefixes << QFileInfo(shim).absolutePath();
    const QString roaming = qEnvironmentVariable("APPDATA");
    if (QDir::isAbsolutePath(roaming)) prefixes << QDir(roaming).filePath("npm");
    const bool arm64 = QSysInfo::currentCpuArchitecture() == "arm64";
    const QStringList architectures = arm64 ? QStringList{"arm64", "x64"} : QStringList{"x64"};
    for (const auto &prefix : prefixes) {
        const QDir modules(QDir(prefix).filePath("node_modules"));
        for (const auto &architecture : architectures) {
            const QString binary = "tokens-cli-win32-" + architecture + "-msvc/bin/tokens.exe";
            for (const auto &file : {modules.filePath(binary), modules.filePath("tokens-cli/node_modules/" + binary)})
                if (QFileInfo(file).isFile()) return QDir::cleanPath(file);
        }
    }
    return {};
#else
    return QStandardPaths::findExecutable("tokens");
#endif
}
}

TokensDialog::TokensDialog(QWidget *parent) : QDialog(parent) {
    setWindowTitle(tr("Tokens usage"));
    resize(680, 450);
    auto *layout = new QVBoxLayout(this);
    layout->setContentsMargins(20, 20, 20, 20);
    layout->setSpacing(12);
    auto *intro = new QLabel(tr("Preview usage from supported coding clients and upload it to Tokens. Usage from public profiles can appear on the leaderboard."), this);
    intro->setWordWrap(true);
    layout->addWidget(intro);

    auto *actions = new QHBoxLayout;
    login_ = new QPushButton(tr("Sign in with GitHub"), this);
    login_->setObjectName("tokensLogin");
    preview_ = new QPushButton(tr("Preview usage"), this);
    preview_->setObjectName("tokensPreview");
    upload_ = new QPushButton(tr("Upload usage…"), this);
    upload_->setObjectName("tokensUpload");
    for (auto *button : {login_, preview_, upload_}) {
        button->setAutoDefault(false);
        actions->addWidget(button);
    }
    actions->addStretch();
    layout->addLayout(actions);

    status_ = new QLabel(this);
    status_->setObjectName("tokensStatus");
    status_->setTextFormat(Qt::PlainText);
    status_->setWordWrap(true);
    layout->addWidget(status_);
    output_ = new QPlainTextEdit(this);
    output_->setObjectName("tokensOutput");
    output_->setReadOnly(true);
    output_->setAccessibleName(tr("Tokens CLI output"));
    output_->setPlaceholderText(tr("Command output will appear here."));
    layout->addWidget(output_, 1);

    auto *footer = new QDialogButtonBox(QDialogButtonBox::Close, this);
    close_ = footer->button(QDialogButtonBox::Close);
    close_->setText(tr("Close"));
    copyInstall_ = footer->addButton(tr("Copy install command"), QDialogButtonBox::ActionRole);
    refresh_ = footer->addButton(tr("Detect CLI"), QDialogButtonBox::ActionRole);
    refresh_->setObjectName("tokensDetect");
    auto *guide = footer->addButton(tr("Tokens documentation"), QDialogButtonBox::HelpRole);
    stop_ = footer->addButton(tr("Stop command"), QDialogButtonBox::ActionRole);
    connect(footer, &QDialogButtonBox::rejected, this, &TokensDialog::reject);
    connect(copyInstall_, &QPushButton::clicked, this, [this] {
        QApplication::clipboard()->setText(installCommand);
        status_->setText(tr("Install command copied. Run it in a terminal, then select Detect CLI."));
    });
    connect(refresh_, &QPushButton::clicked, this, &TokensDialog::refreshCli);
    connect(guide, &QPushButton::clicked, this, [this] {
        if (!QDesktopServices::openUrl(QUrl("https://tokens.ci/docs")))
            QMessageBox::warning(this, windowTitle(), tr("Could not open the browser."));
    });
    connect(stop_, &QPushButton::clicked, this, [this] {
        stopRequested_ = true;
        process_.kill();
    });
    layout->addWidget(footer);

    connect(login_, &QPushButton::clicked, this, [this] {
        run({"login"}, tr("Complete the GitHub sign-in in your browser."));
    });
    connect(preview_, &QPushButton::clicked, this, [this] {
        run({"submit", "--dry-run"}, tr("Preparing usage preview…"));
    });
    connect(upload_, &QPushButton::clicked, this, [this] {
        QMessageBox confirm(QMessageBox::Question, tr("Upload Tokens usage"),
                           tr("Upload aggregated usage for supported clients to your configured Tokens service?"),
                           QMessageBox::Cancel, this);
        auto *submit = confirm.addButton(tr("Upload usage"), QMessageBox::AcceptRole);
        confirm.setDefaultButton(QMessageBox::Cancel);
        confirm.exec();
        if (confirm.clickedButton() == submit)
            run({"submit"}, tr("Uploading usage…"));
    });

    auto environment = QProcessEnvironment::systemEnvironment();
    environment.insert("NO_COLOR", "1");
    process_.setProcessEnvironment(environment);
    process_.setWorkingDirectory(QDir::homePath());
    process_.setStandardInputFile(QProcess::nullDevice());
    process_.setProcessChannelMode(QProcess::MergedChannels);
    connect(&process_, &QProcess::readyRead, this, &TokensDialog::readOutput);
    connect(&process_, &QProcess::errorOccurred, this, [this](QProcess::ProcessError error) {
        if (error != QProcess::FailedToStart) return;
        status_->setText(tr("Could not start tokens-cli: %1").arg(process_.errorString()));
        setRunning(false);
    });
    connect(&process_, &QProcess::finished, this, [this](int code, QProcess::ExitStatus exitStatus) {
        readOutput();
        if (stopRequested_) status_->setText(tr("Command stopped. If you were uploading, check your Tokens profile before retrying."));
        else if (exitStatus == QProcess::NormalExit && code == 0) status_->setText(tr("Command completed."));
        else status_->setText(tr("Command failed. See the output below."));
        setRunning(false);
    });
    refreshCli();
}

void TokensDialog::reject() {
    if (process_.state() == QProcess::NotRunning) QDialog::reject();
}

void TokensDialog::refreshCli() {
    program_ = findTokensProgram();
    status_->setText(program_.isEmpty()
        ? tr("tokens-cli was not found. Install it with npm, then detect it again.")
        : tr("tokens-cli is ready. Sign in if this is your first upload."));
    setRunning(false);
}

void TokensDialog::run(const QStringList &arguments, const QString &status) {
    if (program_.isEmpty() || process_.state() != QProcess::NotRunning) return;
    outputBytes_.clear();
    output_->clear();
    stopRequested_ = false;
    status_->setText(status);
    setRunning(true);
    process_.start(program_, arguments);
}

void TokensDialog::readOutput() {
    const QByteArray chunk = process_.readAll();
    if (chunk.isEmpty()) return;
    outputBytes_ += chunk;
    constexpr qsizetype maxOutputBytes = 64 * 1024;
    if (outputBytes_.size() > maxOutputBytes) outputBytes_ = outputBytes_.last(maxOutputBytes);
    output_->setPlainText(QString::fromUtf8(outputBytes_));
    output_->verticalScrollBar()->setValue(output_->verticalScrollBar()->maximum());
}

void TokensDialog::setRunning(bool running) {
    const bool available = !program_.isEmpty();
    for (auto *button : {login_, preview_, upload_}) button->setEnabled(!running && available);
    copyInstall_->setVisible(!available);
    refresh_->setEnabled(!running);
    stop_->setVisible(running);
    close_->setEnabled(!running);
}
