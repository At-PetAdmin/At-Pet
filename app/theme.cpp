#include "theme.h"

#include <QGuiApplication>
#include <QList>
#include <QPair>
#include <QPalette>
#include <QSettings>

namespace uitheme {
namespace {

QString hex(const QColor &color) {
    return color.name(QColor::HexRgb);
}

QString alpha(const QColor &color, int alphaValue) {
    QColor blended = color;
    blended.setAlpha(alphaValue);
    return blended.name(QColor::HexArgb);
}

QString expandTokens(QString text, const Palette &p) {
    const QList<QPair<QLatin1String, QString>> tokens = {
        {QLatin1String("@window@"), hex(p.window)},
        {QLatin1String("@surface@"), hex(p.surface)},
        {QLatin1String("@surfaceAlt@"), hex(p.surfaceAlt)},
        {QLatin1String("@border@"), hex(p.border)},
        {QLatin1String("@borderStrong@"), hex(p.borderStrong)},
        {QLatin1String("@hover@"), hex(p.hover)},
        {QLatin1String("@pressed@"), hex(p.pressed)},
        {QLatin1String("@text@"), hex(p.text)},
        {QLatin1String("@textSecondary@"), hex(p.textSecondary)},
        {QLatin1String("@textFaint@"), hex(p.textFaint)},
        {QLatin1String("@onAccent@"), hex(p.onAccent)},
        {QLatin1String("@accent@"), hex(p.accent)},
        {QLatin1String("@accentHover@"), hex(p.accentHover)},
        {QLatin1String("@accentPressed@"), hex(p.accentPressed)},
        {QLatin1String("@selectionBg@"), hex(p.selectionBg)},
        {QLatin1String("@selectionText@"), hex(p.selectionText)},
        {QLatin1String("@tooltipBg@"), hex(p.tooltipBg)},
        {QLatin1String("@tooltipText@"), hex(p.tooltipText)},
        {QLatin1String("@tooltipBorder@"), hex(p.tooltipBorder)},
        {QLatin1String("@dangerText@"), hex(p.dangerText)},
        {QLatin1String("@dangerBorder@"), alpha(p.dangerText, p.dark ? 96 : 80)},
        {QLatin1String("@dangerBg@"), alpha(p.dangerText, p.dark ? 28 : 16)},
        {QLatin1String("@scrollHandle@"), hex(p.scrollHandle)},
        {QLatin1String("@scrollHandleHover@"), hex(p.scrollHandleHover)},
        {QLatin1String("@checkIcon@"), p.dark ? QStringLiteral(":/integrations/check-dark.xpm") : QStringLiteral(":/integrations/check-light.xpm")},
    };
    for (const auto &token : tokens)
        text.replace(token.first, token.second);
    return text;
}

Palette lightPalette() {
    Palette p;
    p.dark = false;
    p.window = QColor(0xfa, 0xfa, 0xfa);
    p.surface = QColor(0xff, 0xff, 0xff);
    p.surfaceAlt = QColor(0xf5, 0xf5, 0xf5);
    p.border = QColor(0xe4, 0xe4, 0xe4);
    p.borderStrong = QColor(0xc9, 0xc9, 0xc9);
    p.hover = QColor(0xec, 0xec, 0xec);
    p.pressed = QColor(0xe0, 0xe0, 0xe0);
    p.text = QColor(0x17, 0x17, 0x17);
    p.textSecondary = QColor(0x6f, 0x6f, 0x6f);
    p.textFaint = QColor(0x8f, 0x8f, 0x8f);
    p.onAccent = QColor(0xff, 0xff, 0xff);
    p.accent = QColor(0x17, 0x17, 0x17);
    p.accentHover = QColor(0x30, 0x30, 0x30);
    p.accentPressed = QColor(0x0a, 0x0a, 0x0a);
    p.selectionBg = QColor(0xe4, 0xe4, 0xe4);
    p.selectionText = QColor(0x17, 0x17, 0x17);
    p.tooltipBg = QColor(0x17, 0x17, 0x17);
    p.tooltipText = QColor(0xfa, 0xfa, 0xfa);
    p.tooltipBorder = QColor(0x17, 0x17, 0x17);
    p.statusOk = QColor(0x16, 0xa3, 0x4a);
    p.statusWarn = QColor(0xd9, 0x77, 0x06);
    p.statusError = QColor(0xdc, 0x26, 0x26);
    p.dangerText = QColor(0xdc, 0x26, 0x26);
    p.scrollHandle = QColor(0xd6, 0xd6, 0xd6);
    p.scrollHandleHover = QColor(0xbd, 0xbd, 0xbd);
    p.previewCard = QColor(0xff, 0xff, 0xff);
    p.previewCardBorder = QColor(0xe4, 0xe4, 0xe4);
    p.checkerA = QColor(0xf0, 0xf0, 0xf0);
    p.checkerB = QColor(0xe7, 0xe7, 0xe7);
    p.allowGreen = QColor(0x16, 0xa3, 0x4a);
    p.allowGreenHover = QColor(0x15, 0x80, 0x3d);
    return p;
}

Palette darkPalette() {
    Palette p;
    p.dark = true;
    p.window = QColor(0x0d, 0x0d, 0x0d);
    p.surface = QColor(0x16, 0x16, 0x16);
    p.surfaceAlt = QColor(0x1d, 0x1d, 0x1d);
    p.border = QColor(0x2a, 0x2a, 0x2a);
    p.borderStrong = QColor(0x3f, 0x3f, 0x3f);
    p.hover = QColor(0x22, 0x22, 0x22);
    p.pressed = QColor(0x19, 0x19, 0x19);
    p.text = QColor(0xed, 0xed, 0xed);
    p.textSecondary = QColor(0x9b, 0x9b, 0x9b);
    p.textFaint = QColor(0x7a, 0x7a, 0x7a);
    p.onAccent = QColor(0x11, 0x11, 0x11);
    p.accent = QColor(0xed, 0xed, 0xed);
    p.accentHover = QColor(0xff, 0xff, 0xff);
    p.accentPressed = QColor(0xcf, 0xcf, 0xcf);
    p.selectionBg = QColor(0x2f, 0x2f, 0x2f);
    p.selectionText = QColor(0xed, 0xed, 0xed);
    p.tooltipBg = QColor(0x26, 0x26, 0x26);
    p.tooltipText = QColor(0xed, 0xed, 0xed);
    p.tooltipBorder = QColor(0x3a, 0x3a, 0x3a);
    p.statusOk = QColor(0x3f, 0xb9, 0x50);
    p.statusWarn = QColor(0xd2, 0x99, 0x22);
    p.statusError = QColor(0xf8, 0x51, 0x49);
    p.dangerText = QColor(0xf8, 0x51, 0x49);
    p.scrollHandle = QColor(0x33, 0x33, 0x33);
    p.scrollHandleHover = QColor(0x45, 0x45, 0x45);
    p.previewCard = QColor(0x16, 0x16, 0x16);
    p.previewCardBorder = QColor(0x2a, 0x2a, 0x2a);
    p.checkerA = QColor(0x1c, 0x1c, 0x1c);
    p.checkerB = QColor(0x14, 0x14, 0x14);
    p.allowGreen = QColor(0x23, 0x86, 0x36);
    p.allowGreenHover = QColor(0x2e, 0xa0, 0x43);
    return p;
}

} // namespace

Mode modeFromSettings() {
    const QString value = QSettings().value(QStringLiteral("ui/theme"), QStringLiteral("system")).toString();
    if (value == QLatin1String("light"))
        return Mode::Light;
    if (value == QLatin1String("dark"))
        return Mode::Dark;
    return Mode::System;
}

Palette paletteFor(bool dark) {
    return dark ? darkPalette() : lightPalette();
}

namespace {
#if defined(Q_OS_WIN)
// Qt's palette does not reliably follow the app light/dark preference on
// Windows 10, so read the user's choice straight from the registry.
bool systemPrefersDark() {
    const QSettings personalize(
        QStringLiteral("HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize"),
        QSettings::NativeFormat);
    return !personalize.value(QStringLiteral("AppsUseLightTheme"), 1).toBool();
}
#else
bool systemPrefersDark() {
    return QGuiApplication::palette().window().color().lightness() < 128;
}
#endif
} // namespace

Palette resolvePalette(Mode mode) {
    if (mode == Mode::System)
        return paletteFor(systemPrefersDark());
    return paletteFor(mode == Mode::Dark);
}

QString settingsDialogStyle(const Palette &p, Material material) {
    QString style = expandTokens(QStringLiteral(R"qss(
QWidget { background: transparent; color: @text@; font-family: 'Segoe UI', 'Microsoft YaHei', sans-serif; font-size: 13px; }
/* The QDialog rule must stay after QWidget: both are single type selectors,
   and the later rule wins the cascade. Placing it first would let the
   transparent QWidget rule erase the dialog background and leak the native
   (dark-mode) window color through. */
QDialog { background-color: @window@; }
QToolTip { background-color: @tooltipBg@; color: @tooltipText@; border: 1px solid @tooltipBorder@; padding: 4px 6px; }
QTabWidget::pane { border: 1px solid @border@; background: @surface@; border-radius: 10px; top: -1px; }
QTabBar { background: transparent; }
QTabBar::tab { background: transparent; color: @textSecondary@; padding: 10px 22px; margin-right: 2px; border: none; border-bottom: 2px solid transparent; font-weight: 600; }
QTabBar::tab:selected { color: @text@; border-bottom: 2px solid @accent@; }
QTabBar::tab:hover:!selected { color: @text@; border-bottom: 2px solid @borderStrong@; }
QGroupBox { font-weight: 600; border: 1px solid @border@; border-radius: 10px; margin-top: 14px; padding: 20px 14px 14px 14px; color: @text@; background: @surface@; }
QGroupBox::title { subcontrol-origin: margin; subcontrol-position: top left; left: 14px; padding: 0 6px; }
QListWidget { background: @surfaceAlt@; border: 1px solid @border@; border-radius: 8px; color: @text@; padding: 4px; outline: none; }
QListWidget::item { padding: 9px 12px; border-radius: 6px; margin-bottom: 2px; }
QListWidget::item:hover { background: @hover@; }
QListWidget::item:selected { background: @selectionBg@; color: @selectionText@; }
QPushButton { background: @surface@; border: 1px solid @border@; border-radius: 7px; color: @text@; padding: 8px 18px; font-weight: 500; }
QPushButton:hover { background: @hover@; border-color: @borderStrong@; }
QPushButton:pressed { background: @pressed@; }
QPushButton:focus { border-color: @accent@; }
QPushButton:disabled { background: transparent; color: @textFaint@; border-color: @border@; }
QPushButton#primaryBtn { background: @accent@; border: 1px solid @accent@; font-weight: 600; color: @onAccent@; }
QPushButton#primaryBtn:hover { background: @accentHover@; border-color: @accentHover@; }
QPushButton#primaryBtn:pressed { background: @accentPressed@; }
QPushButton#dangerBtn { background: transparent; border: 1px solid @dangerBorder@; font-weight: 500; color: @dangerText@; }
QPushButton#dangerBtn:hover { background: @dangerBg@; border-color: @dangerText@; }
QPushButton#dangerBtn:pressed { background: @dangerBg@; color: @dangerText@; }
QComboBox, QSpinBox { background: @surfaceAlt@; border: 1px solid @border@; border-radius: 6px; color: @text@; padding: 6px 10px; min-height: 20px; selection-background-color: @selectionBg@; selection-color: @selectionText@; }
QComboBox:hover, QSpinBox:hover { border-color: @borderStrong@; }
QComboBox:focus, QSpinBox:focus { border-color: @accent@; }
QComboBox::drop-down { subcontrol-origin: padding; subcontrol-position: center right; width: 24px; border: none; }
QComboBox QAbstractItemView { background: @surface@; border: 1px solid @border@; border-radius: 6px; color: @text@; selection-background-color: @selectionBg@; selection-color: @selectionText@; padding: 4px; outline: none; }
QCheckBox { color: @text@; spacing: 10px; }
QCheckBox::indicator { width: 18px; height: 18px; border-radius: 5px; border: 1px solid @borderStrong@; background: @surfaceAlt@; }
QCheckBox::indicator:hover { border-color: @accent@; }
QCheckBox::indicator:checked { background: @accent@; border-color: @accent@; image: url(@checkIcon@); }
QCheckBox::indicator:disabled { border-color: @border@; background: transparent; }
QLabel { color: @textSecondary@; }
QLabel#settingsCaption { color: @text@; font-size: 14px; font-weight: 600; }
QFrame[agentCard="true"] { background: @surfaceAlt@; border: 1px solid @border@; border-radius: 8px; }
QLineEdit, QPlainTextEdit, QTextBrowser { background: @surfaceAlt@; border: 1px solid @border@; border-radius: 6px; padding: 8px; color: @text@; selection-background-color: @selectionBg@; selection-color: @selectionText@; }
QScrollArea { border: none; background: transparent; }
QScrollBar:vertical { background: transparent; width: 10px; margin: 2px; }
QScrollBar::handle:vertical { background: @scrollHandle@; border-radius: 4px; min-height: 28px; }
QScrollBar::handle:vertical:hover { background: @scrollHandleHover@; }
QScrollBar::add-line:vertical, QScrollBar::sub-line:vertical { height: 0; }
QScrollBar::add-page:vertical, QScrollBar::sub-page:vertical { background: transparent; }
    )qss"), p);
    style += expandTokens(QStringLiteral(R"qss(
QPushButton[materialChoice="true"] { padding: 7px 13px; border-radius: 15px; }
QPushButton[materialChoice="true"]:checked { background: @accent@; color: @onAccent@; border-color: @accent@; font-weight: 600; }
    )qss"), p);
    if (material == Material::Solid)
        return style;
    const bool liquid = material == Material::Liquid;
    const bool aero = material == Material::Frosted;
    const bool mica = material == Material::Mica;
    const QString pane = alpha(p.surface, liquid ? 48 : aero ? 178 : mica ? 95 : 43);
    const QString panel = alpha(p.surface, liquid ? 95 : aero ? 184 : mica ? 170 : 90);
    const QString edge = liquid || aero ? alpha(Qt::white, p.dark ? 70 : 198)
                                       : alpha(p.text, p.dark ? 40 : 26);
    style += expandTokens(QStringLiteral(R"qss(
QTabWidget::pane { background: %1; border: 1px solid %3; border-radius: 18px; top: 0; }
QTabBar::tab { padding: 9px 16px; margin: 0 5px 10px 0; border: 1px solid transparent; border-radius: 16px; }
QTabBar::tab:selected { background: @accent@; color: @onAccent@; border: 1px solid @accent@; }
QTabBar::tab:hover:!selected { background: %2; border: 1px solid %3; }
QGroupBox, QFrame[agentCard="true"], QListWidget { background: %2; border: 1px solid %3; border-radius: 14px; }
QListWidget { padding: 6px; }
QListWidget::item { padding: 11px 10px; border-radius: 10px; }
QListWidget::item:selected { background: @selectionBg@; color: @selectionText@; font-weight: 600; }
QPushButton, QComboBox, QSpinBox, QDoubleSpinBox, QLineEdit, QPlainTextEdit, QTextBrowser, QTableWidget { background: %4; border: 1px solid %3; border-radius: 10px; }
QPushButton:hover, QComboBox:hover, QLineEdit:focus { border-color: @accent@; background: @hover@; }
QPushButton:disabled { color: @textFaint@; background: %1; }
QHeaderView::section { background: @surfaceAlt@; color: @textSecondary@; padding: 6px; border: none; }
QPushButton#primaryBtn { padding: 10px; border-radius: 12px; }
QPushButton[materialChoice="true"] { border-radius: 15px; }
QDoubleSpinBox { padding: 6px 10px; min-height: 20px; }
QComboBox::drop-down { width: 26px; }
QComboBox::down-arrow { width: 8px; height: 8px; }
    )qss").arg(pane, panel, edge, liquid
            ? QStringLiteral("qlineargradient(x1:0,y1:0,x2:0.15,y2:1,stop:0 %1,stop:0.55 %2,stop:1 %3)")
                  .arg(alpha(p.surface, 208), alpha(p.surface, 85), alpha(p.surface, 140))
            : alpha(p.surface, 176)), p);
    if (aero) {
        const QString gloss = QStringLiteral("qlineargradient(x1:0,y1:0,x2:0,y2:1,stop:0 %1,stop:0.49 %2,stop:0.5 %3,stop:1 %4)")
            .arg(alpha(p.surface,245), alpha(p.surface,175), alpha(p.selectionBg,210), alpha(p.surface,195));
        style += expandTokens(QStringLiteral(R"qss(
QTabWidget::pane { border: 1px solid @border@; border-radius: 5px; }
QTabBar::tab { background: %1; color: @text@; margin: 0 2px 0 0; border: 1px solid %2; border-top-left-radius: 6px; border-top-right-radius: 6px; border-bottom-left-radius: 0; border-bottom-right-radius: 0; }
QTabBar::tab:selected { background: @surface@; color: @accent@; border-color: %2; border-bottom-color: @surface@; }
QPushButton { background: %1; border: 1px solid %2; border-radius: 5px; }
QPushButton[materialChoice="true"] { border-radius: 5px; }
QPushButton#primaryBtn { border-radius: 6px; background: qlineargradient(x1:0,y1:0,x2:0,y2:1,stop:0 @accentHover@,stop:0.48 @accent@,stop:0.5 @accentPressed@,stop:1 @accent@); }
QGroupBox, QListWidget, QFrame[agentCard="true"], QComboBox, QSpinBox, QDoubleSpinBox, QListWidget::item { border-radius: 5px; border: 1px solid @border@; }
QListWidget::item { border-color: transparent; }
QListWidget::item:selected { border-color: %2; background: %1; }
        )qss").arg(gloss, p.dark ? "#658fae" : "#82a9c6"), p);
    } else if (liquid) {
        style += expandTokens(QStringLiteral(R"qss(
QTabWidget::pane { border-radius: 25px; }
QTabBar::tab:selected { background: transparent; color: @text@; border: 1px solid transparent; }
QListWidget::item:selected {
    background: %1; color: @text@; border: 1px solid %2;
}
QPushButton, QComboBox, QSpinBox, QDoubleSpinBox, QGroupBox, QListWidget, QFrame[agentCard="true"] {
    border: 1px solid %2; border-radius: 16px;
}
QPushButton#primaryBtn { border-radius: 19px; }
QListWidget::item { border-radius: 18px; }
        )qss").arg(alpha(p.surface,120), alpha(Qt::white, p.dark ? 85 : 215)), p);
    } else {
        // Both Fluent generations use a restrained accent line. Mica uses
        // rounded elevated cards, while Acrylic keeps the straighter Win10 edges.
        style += expandTokens(QStringLiteral(R"qss(
QTabWidget::pane, QGroupBox, QListWidget, QFrame[agentCard="true"] { border-radius: %1px; }
QTabBar::tab, QTabBar::tab:hover:!selected { border: none; border-bottom: 3px solid transparent; border-radius: 0; color: @text@; }
QTabBar::tab:selected { background: transparent; color: @text@; border: none; border-bottom: 3px solid @accent@; border-radius: 0; }
QPushButton, QPushButton#primaryBtn, QPushButton[materialChoice="true"], QComboBox, QSpinBox, QDoubleSpinBox, QListWidget::item { border-radius: %2px; }
QListWidget::item:selected { border-left: 3px solid @accent@; background: %3; }
        )qss").arg(mica ? 9 : 2).arg(mica ? 5 : 2).arg(alpha(p.text, 23)), p);
    }
    return style;
}

QString permissionDialogStyle(const Palette &p) {
    const QString allow = hex(p.allowGreen);
    return expandTokens(QStringLiteral(R"qss(
QDialog { background: @surface@; color: @text@; }
QLabel { color: @text@; }
QPushButton { min-width: 100px; padding: 7px 12px; border-radius: 6px; background: @surfaceAlt@; border: 1px solid @border@; color: @text@; }
QPushButton:hover { background: @hover@; border-color: @borderStrong@; }
QPushButton#allowOnceBtn { background: %1; color: #ffffff; border: 1px solid %1; font-weight: 600; }
QPushButton#allowOnceBtn:hover { background: %2; border-color: %2; }
QPushButton#denyBtn { background: @surfaceAlt@; border: 1px solid @border@; color: @text@; }
    )qss").arg(allow, hex(p.allowGreenHover)), p);
}

} // namespace uitheme
