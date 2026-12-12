#include "petconfig.h"
#include "petlibrary.h"
#include "testsettings.h"

#include <QFile>
#include <QImage>
#include <QJsonDocument>
#include <QTemporaryDir>
#ifdef Q_OS_WIN
#include <qt_windows.h>
#endif

namespace {
bool save(const QString &path, const QByteArray &data) {
    QFile file(path);
    return file.open(QIODevice::WriteOnly) && file.write(data) == data.size();
}
}

class PetLibraryTest : public QObject {
    Q_OBJECT
private slots:
    void initTestCase() { isolateTestSettings(); }

    void importAndResolveConflicts() {
        QTemporaryDir root;
        QVERIFY(root.isValid());
        const QString library = root.filePath("pets");
        const QString config = root.filePath("pet.json");
        const QString sprite = root.filePath("source.PNG");
        QImage image(32, 32, QImage::Format_ARGB32);
        image.fill(Qt::red);
        QVERIFY(image.save(sprite));
        QVERIFY(save(config, "\xEF\xBB\xBF" R"({"name":"builtin-claude","cell":[16,16],"spriteSheet":"old.png"})"));
        const auto first = petlibrary::importFiles(library, config, sprite);
        QVERIFY2(first.error.isEmpty(), qPrintable(first.error));
        QCOMPARE(first.id, QString("builtin-claude-2"));
        QCOMPARE(petlibrary::importFiles(library, config, sprite).id, QString("builtin-claude-3"));
        const QDir entry(QDir(library).filePath(first.id));
        QFile file(entry.filePath("pet.json"));
        QVERIFY(file.open(QIODevice::ReadOnly));
        const auto json = QJsonDocument::fromJson(file.readAll()).object();
        QVERIFY(!json.contains("spriteSheet"));
        QCOMPARE(json.value("sprite").toString(), QString("spritesheet.png"));
        QVERIFY(entry.exists("spritesheet.png"));
        QVERIFY(save(config, "invalid"));
        QVERIFY(petlibrary::importFiles(library, config, sprite).id.isEmpty());
        QVERIFY(save(config, R"({"cell":[33,32]})"));
        QVERIFY(petlibrary::importFiles(library, config, sprite).id.isEmpty());
        QVERIFY(save(config, R"({"cell":[16,16]})"));
        QVERIFY(petlibrary::importFiles(library, config, config).id.isEmpty());
        QCOMPARE(QDir(library).entryList(QDir::Dirs | QDir::NoDotAndDotDot | QDir::Hidden).size(), 2);
    }

    void folderImportAndRollback() {
        QTemporaryDir root;
        QVERIFY(root.isValid());
        QDir library(root.filePath("library"));
        const QString source = root.filePath("default");
        QVERIFY(QDir().mkpath(source + "/assets"));
        QVERIFY(petlibrary::importFolder(library.path(), source).id.isEmpty());
        QVERIFY(save(source + "/pet.json", "{}"));
        const QString asset = source + "/assets/sheet.png";
        QVERIFY(save(asset, "content"));
        QCOMPARE(petlibrary::importFolder(library.path(), source).id, QString("default-2"));
        QVERIFY(library.exists("default-2/assets/sheet.png"));
        QVERIFY(petlibrary::importFolder(source, source).id.isEmpty());
#ifdef Q_OS_WIN
        HANDLE lock = CreateFileW(reinterpret_cast<LPCWSTR>(asset.utf16()), GENERIC_READ, 0,
                                  nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
        QVERIFY(lock != INVALID_HANDLE_VALUE);
        const auto failed = petlibrary::importFolder(library.path(), source);
        CloseHandle(lock);
        QVERIFY(failed.id.isEmpty());
        QVERIFY(!failed.error.isEmpty());
        QCOMPARE(library.entryList(QDir::Dirs | QDir::NoDotAndDotDot | QDir::Hidden), QStringList{"default-2"});
#endif
    }

    void displayAndImportRules() {
        const QJsonObject def{{"frameWidth", 64}, {"cell", QJsonObject{{"width", 32}, {"height", 24}}},
                              {"fps", 7}, {"animations", QJsonObject{{"walk", QJsonObject{{"fps", 18}}}}}};
        QCOMPARE(petconfig::frameSize(def), QSize(64, 24));
        QCOMPARE(petconfig::importSize(def), QSize(32, 24));
        QCOMPARE(petconfig::frameSize({}), QSize(128, 128));
        QCOMPARE(petconfig::scale(def), 1.0);
        QCOMPARE(petconfig::scale({}), 4.0);
        QCOMPARE(petconfig::defaultFps(def, "idle"), 7);
        QCOMPARE(petconfig::defaultFps(def, "walk"), 18);
        QSettings().setValue("animationFps/pet%201/a%2Fb", 21);
        QCOMPARE(petconfig::savedFps("pet 1", "a/b", 18), 21);
    }
};

QTEST_GUILESS_MAIN(PetLibraryTest)
#include "tst_petlibrary.moc"
