#include "agentdiscovery.h"

#include <QDir>
#include <QFileInfo>
#include <QStandardPaths>
#include <QStringList>

#ifdef Q_OS_WIN
#include <QSettings>
#include <qt_windows.h>
#include <tlhelp32.h>
#endif

namespace {
struct AgentProbe {
    const char *key;
    QStringList commands;
    QStringList desktopPaths;
};

const AgentProbe probes[] = {
    {"githubcopilot", {"copilot"}, {}},
    {"zcode", {"zcode"}, {}},
    {"kimicode", {"kimi", "kimi-code"}, {}},
    {"deepseekharness", {"dsh", "deepseek-harness"}, {}},
    {"opencode", {"opencode"}, {"OpenCode/OpenCode.exe", "OpenCode.app"}},
    {"antigravity", {"antigravity"}, {"Antigravity/Antigravity.exe", "Antigravity.app"}},
    {"commandcode", {"command-code"}, {}},
    {"claudecode", {"claude"}, {}},
    {"openaicodex", {"codex"}, {"Codex/Codex.exe", "Codex.app"}},
    {"geminicli", {"gemini"}, {}},
    {"grokbuild", {"grok"}, {"Grok Build/Grok Build.exe", "Grok Build.app"}},
    {"mimocode", {"mimo", "mimocode"}, {}},
    {"xiaomimimoagent", {"mimoagent"}, {}},
    {"windsurf", {"windsurf"}, {"Windsurf/Windsurf.exe", "Windsurf.app"}},
    {"workbuddy", {"workbuddy", "codebuddy"}, {"WorkBuddy/WorkBuddy.exe", "WorkBuddy.app",
                                               "CodeBuddy/CodeBuddy.exe", "CodeBuddy.app"}},
    {"penguinharness", {"penguin-harness"}, {}},
    {"trae", {"trae"}, {"Trae/Trae.exe", "Trae.app"}},
    {"traecn", {"trae-cn"}, {"Trae CN/Trae CN.exe", "Trae CN.app"}},
    {"qoder", {"qoder", "qodercli"}, {"Qoder/Qoder.exe", "Qoder.app"}},
    {"qodercn", {"qoder-cn", "lingma"}, {"Qoder CN/Qoder CN.exe", "Qoder CN.app", "Lingma/Lingma.exe", "Lingma.app"}},
    {"qwencode", {"qwen"}, {}},
};

#ifdef Q_OS_WIN
QSet<QString> runningExecutables() {
    QSet<QString> executables;
    DWORD currentSession = 0;
    if (!ProcessIdToSessionId(GetCurrentProcessId(), &currentSession))
        return executables;
    const HANDLE snapshot = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
    if (snapshot == INVALID_HANDLE_VALUE)
        return executables;
    PROCESSENTRY32W entry{};
    entry.dwSize = sizeof(entry);
    if (Process32FirstW(snapshot, &entry)) {
        do {
            DWORD session = 0;
            if (ProcessIdToSessionId(entry.th32ProcessID, &session) && session == currentSession)
                executables.insert(QString::fromWCharArray(entry.szExeFile).toLower());
        } while (Process32NextW(snapshot, &entry));
    }
    CloseHandle(snapshot);
    return executables;
}

bool hasWindowsApp(const QString &executable) {
    const QString key = QStringLiteral("\\Software\\Microsoft\\Windows\\CurrentVersion\\App Paths\\") + executable;
    for (const QString &hive : {QStringLiteral("HKEY_CURRENT_USER"), QStringLiteral("HKEY_LOCAL_MACHINE")}) {
        const QSettings registry(hive + key, QSettings::NativeFormat);
        if (QFileInfo(registry.value("Default").toString()).isFile())
            return true;
    }
    return false;
}
#endif
}

QSet<QString> agentdiscovery::scan() {
    QSet<QString> detected;
    const QString home = QDir::homePath();
    QStringList roots;
#ifdef Q_OS_WIN
    const QString local = qEnvironmentVariable("LOCALAPPDATA");
    if (!local.isEmpty())
        roots << local << QDir(local).filePath("Programs");
    roots << qEnvironmentVariable("ProgramFiles") << qEnvironmentVariable("ProgramFiles(x86)")
          << qEnvironmentVariable("ProgramW6432");
    const QSet<QString> running = runningExecutables();
    const QSettings packages(QStringLiteral("HKEY_CURRENT_USER\\Software\\Classes\\Local Settings\\Software\\Microsoft\\Windows\\CurrentVersion\\AppModel\\Repository\\Packages"),
                             QSettings::NativeFormat);
    for (const QString &package : packages.childGroups()) {
        if (package.startsWith(QStringLiteral("OpenAI.Codex_"), Qt::CaseInsensitive)) {
            detected.insert(QStringLiteral("openaicodex"));
            break;
        }
    }
#elif defined(Q_OS_MACOS)
    roots << QStringLiteral("/Applications") << QDir(home).filePath("Applications");
#endif
    roots.removeAll(QString());
    roots.removeDuplicates();

    for (const AgentProbe &probe : probes) {
        bool found = false;
        for (const QString &command : probe.commands) {
            if (!QStandardPaths::findExecutable(command).isEmpty() ||
                !QStandardPaths::findExecutable(command, {QDir(home).filePath(".local/bin")}).isEmpty()) {
                found = true;
                break;
            }
#ifdef Q_OS_WIN
            const QString executable = command + QStringLiteral(".exe");
            if (running.contains(executable) || hasWindowsApp(executable)) {
                found = true;
                break;
            }
#endif
        }
        for (const QString &relative : probe.desktopPaths) {
            if (found) break;
#ifdef Q_OS_WIN
            if (!relative.endsWith(QStringLiteral(".exe"))) continue;
            const QString executable = QFileInfo(relative).fileName();
            found = found || running.contains(executable.toLower()) || hasWindowsApp(executable);
#elif defined(Q_OS_MACOS)
            if (!relative.endsWith(QStringLiteral(".app"))) continue;
#endif
            for (const QString &root : roots) {
                const QFileInfo app(QDir(root).filePath(relative));
#ifdef Q_OS_MACOS
                found = found || app.isDir();
#else
                found = found || app.isFile();
#endif
            }
        }
        if (found)
            detected.insert(QLatin1String(probe.key));
    }
    return detected;
}
