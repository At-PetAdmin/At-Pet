#include "settingsdialog.h"
#include "testsettings.h"

#include <QListWidget>
#include <QPushButton>
#include <QPainter>
#include <QTabBar>
#include <QAbstractButton>

class MaterialTest : public QObject {
    Q_OBJECT
private slots:
    void initTestCase() {
        QCoreApplication::setOrganizationName("AtPetTests");
        QCoreApplication::setApplicationName("Materials");
        isolateTestSettings();
    }

    void captionControls() {
        SettingsDialog dialog;
        dialog.show();
        auto *title = dialog.findChild<QWidget *>("settingsTitleBar");
        auto *maximize = dialog.findChild<QAbstractButton *>("captionMaximize");
        auto *minimize = dialog.findChild<QAbstractButton *>("captionMinimize");
        auto *close = dialog.findChild<QAbstractButton *>("captionClose");
        QVERIFY(title && maximize && minimize && close);
        QVERIFY(dialog.windowFlags().testFlag(Qt::FramelessWindowHint));
        QTest::mouseClick(maximize, Qt::LeftButton);
        QTRY_VERIFY(dialog.isMaximized());
        QTest::mouseDClick(title, Qt::LeftButton);
        QTRY_VERIFY(!dialog.isMaximized());
        QTest::mouseClick(minimize, Qt::LeftButton);
        QTRY_VERIFY(dialog.isMinimized());
        dialog.showNormal();
        QTest::mouseClick(close, Qt::LeftButton);
        QTRY_VERIFY(!dialog.isVisible());
    }

    void compositing() {
        for (bool dark : {false, true}) {
            for (auto material : {uitheme::Material::Frosted, uitheme::Material::Liquid,
                                  uitheme::Material::Acrylic, uitheme::Material::Mica, uitheme::Material::Solid}) {
                for (bool native : {false, true}) {
                    QImage image(120, 100, QImage::Format_ARGB32_Premultiplied);
                    image.fill(Qt::black);
                    QPainter painter(&image);
                    uitheme::paintBackdrop(painter, image.rect(), material, dark, native);
                    painter.end();
                    const int alpha = image.pixelColor(50, 45).alpha();
                    QVERIFY(alpha > 0);
                    QCOMPARE(alpha < 255, native && material != uitheme::Material::Solid);
                }
            }
        }
    }

    void liquidNavigation() {
        QSettings().setValue("ui/material", "liquid");
        SettingsDialog dialog;
        dialog.show();
        auto *tabs = dialog.findChild<QTabBar *>();
        QVERIFY(tabs);
        QTest::mouseClick(tabs, Qt::LeftButton, Qt::NoModifier, tabs->tabRect(2).center());
        QCOMPARE(tabs->currentIndex(), 2);
        QTest::qWait(65);
        QTest::mouseClick(tabs, Qt::LeftButton, Qt::NoModifier, tabs->tabRect(0).center());
        QTest::qWait(310);
        QCOMPARE(tabs->currentIndex(), 0);
        QVERIFY(!tabs->grab().isNull());
    }

    void switchAndRestore() {
        QSettings().setValue("ui/material", "unknown");
        SettingsDialog dialog;
        dialog.resize(900, 600);
        dialog.show();
        auto button = [](SettingsDialog &d, const QString &key) {
            return d.findChild<QPushButton *>("material_" + key);
        };
        QVERIFY(button(dialog, "frosted"));
        QVERIFY(button(dialog, "frosted")->isChecked());
        const QStringList keys{"liquid", "acrylic", "mica", "solid", "frosted"};
        auto *list = dialog.findChild<QListWidget *>();
        list->setCurrentRow(1);
        for (const auto &key : keys) {
            auto *choice = button(dialog, key);
            QVERIFY(choice);
            choice->click();
            QApplication::processEvents();
            QVERIFY(choice->isChecked());
            QVERIFY(dialog.rect().contains(choice->geometry()));
            QCOMPARE(QSettings().value("ui/material").toString(), key);
            QCOMPARE(list->currentRow(), 1);
            SettingsDialog restored;
            QVERIFY(button(restored, key)->isChecked());
        }
    }
};

QTEST_MAIN(MaterialTest)
#include "tst_materials.moc"
