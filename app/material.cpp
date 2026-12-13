#include "theme.h"

#include <QApplication>
#include <QPainter>
#include <QImageReader>
#include <QDir>
#include <QRandomGenerator>
#include <QSettings>
#include <QWidget>

#ifdef Q_OS_WIN
#include <qt_windows.h>
#include <dwmapi.h>
#endif

namespace uitheme {

#ifdef Q_OS_WIN
// Older Windows builds expose blur through the optional WCA_ACCENT_POLICY interface.
static bool applyLegacyBlur(HWND hwnd, Material material) {
    struct AccentPolicy { int state, flags; DWORD tint; int animation; };
    struct AttributeData { int attribute; AccentPolicy *policy; SIZE_T size; };
    using SetAttribute = BOOL (WINAPI *)(HWND, AttributeData *);
    static auto setAttribute = reinterpret_cast<SetAttribute>(
        GetProcAddress(GetModuleHandleW(L"user32.dll"), "SetWindowCompositionAttribute"));
    if (!setAttribute)
        return false;
    // Windows 10 can acknowledge acrylic yet render it opaque. Tint the blur ourselves.
    constexpr int disabled = 0, blur = 3;
    const bool enabled = material != Material::Solid && material != Material::Mica;
    AccentPolicy policy{enabled ? blur : disabled, 0, 0, 0};
    AttributeData data{19, &policy, sizeof(policy)};
    return setAttribute(hwnd, &data) && enabled;
}
#endif

bool applyBackdrop(QWidget *window, Material material, bool dark) {
#ifdef Q_OS_WIN
    if (QApplication::platformName() != "windows")
        return false;
    const auto hwnd = reinterpret_cast<HWND>(window->winId());
    const QSettings personalization(
        QStringLiteral("HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize"),
        QSettings::NativeFormat);
    if (!personalization.value("EnableTransparency", true).toBool())
        material = Material::Solid;
    // Use numeric attributes so the binary can also be built with older SDKs.
    constexpr DWORD immersiveDarkMode = 20, systemBackdropType = 38;
    constexpr int none = 1, mainWindow = 2, transientWindow = 3;
    const BOOL darkFrame = dark;
    DwmSetWindowAttribute(hwnd, immersiveDarkMode, &darkFrame, sizeof(darkFrame));
    const int type = material == Material::Solid ? none :
                     material == Material::Mica ? mainWindow : transientWindow;
    const HRESULT result = DwmSetWindowAttribute(hwnd, systemBackdropType, &type, sizeof(type));
    window->setProperty("micaTint", QVariant());
    if (FAILED(result)) {
        if (material == Material::Mica) {
            // Retain only broad colours from Windows' wallpaper cache, never a desktop capture.
            const QString folder = qEnvironmentVariable("APPDATA");
            if (!folder.isEmpty()) {
                QImageReader reader(QDir(folder).filePath("Microsoft/Windows/Themes/TranscodedWallpaper"));
                reader.setDecideFormatFromContent(true);
                reader.setScaledSize(QSize(4, 3));
                const QImage colors = reader.read();
                if (!colors.isNull())
                    window->setProperty("micaTint", colors);
            }
        }
        return applyLegacyBlur(hwnd, material);
    }
    const bool extend = type != none;
    const MARGINS margins = extend ? MARGINS{-1,-1,-1,-1} : MARGINS{};
    return SUCCEEDED(DwmExtendFrameIntoClientArea(hwnd, &margins)) && extend;
#else
    Q_UNUSED(window)
    Q_UNUSED(material)
    Q_UNUSED(dark)
    return false;
#endif
}

Palette materialPalette(Palette p, Material material) {
    if (material == Material::Solid)
        return p;
    const bool liquid = material == Material::Liquid;
    const bool acrylic = material == Material::Acrylic;
    const bool mica = material == Material::Mica;
    const bool aero = material == Material::Frosted;
    p.accent = p.dark ? QColor(liquid ? "#68bbff" : aero ? "#91d8ff" : "#60cdff")
                      : QColor(liquid ? "#0066da" : acrylic ? "#0067b8" : mica ? "#005fb8" : "#176192");
    p.accentHover = p.dark ? p.accent.lighter(110) : p.accent.darker(112);
    p.accentPressed = p.accent.darker(125);
    p.text = p.dark ? "#f5f8ff" : "#17253b";
    p.textSecondary = p.dark ? "#d4dfef" : "#35465e";
    p.textFaint = p.dark ? "#b4c2d8" : "#52647b";
    p.surface = p.dark ? (aero ? "#162c42" : "#252528") : "#ffffff";
    p.surfaceAlt = p.dark ? "#1c1d21" : "#f6f8fb";
    p.border = p.dark ? "#535760" : "#c7ced7";
    p.borderStrong = p.accent;
    p.hover = p.dark ? "#414952" : "#e2effc";
    p.selectionBg = p.dark ? QColor("#304a62") : QColor(aero ? "#c2e8ff" : "#d6eaff");
    p.selectionText = p.text;
    p.previewCard = p.surface;
    p.previewCard.setAlpha(liquid ? 68 : mica ? 185 : 130);
    p.previewCardBorder = QColor(255,255,255,p.dark ? 68 : 210);
    p.checkerA = p.accent;
    p.checkerA.setAlpha(14);
    p.checkerB = p.accent;
    p.checkerB.setAlpha(28);
    return p;
}

static QImage makeGrain() {
    QRandomGenerator random(831);
    QImage image(128, 128, QImage::Format_ARGB32_Premultiplied);
    for (int y = 0; y < image.height(); ++y)
        for (int x = 0; x < image.width(); ++x) {
            const int value = random.bounded(2) ? 255 : 0;
            image.setPixel(x, y, qPremultiply(qRgba(value, value, value, random.bounded(12))));
        }
    return image;
}

void paintBackdrop(QPainter &p, const QRect &rect, Material material, bool dark, bool native) {
    // Replace Qt's opaque dialog fill, including on partial repaints under the animated pet.
    p.setCompositionMode(QPainter::CompositionMode_Source);
    if (material == Material::Solid) {
        p.fillRect(rect, dark ? QColor("#0d0d0d") : QColor("#fafafa"));
        return;
    }
    if (material == Material::Mica) {
        QColor tint(dark ? "#202024" : "#f3f3f5");
        if (native)
            tint.setAlpha(42);
        p.fillRect(rect, tint);
        return;
    }
    if (material == Material::Acrylic) {
        QColor tint(dark ? "#18181b" : "#f5f5f5");
        if (native)
            tint.setAlpha(dark ? 188 : 182);
        p.fillRect(rect, tint);
        p.setCompositionMode(QPainter::CompositionMode_SourceOver);
        static const QImage grain = makeGrain();
        p.fillRect(rect, QBrush(grain));
        return;
    }
    const bool aero = material == Material::Frosted;
    QColor base(dark ? (aero ? "#092f54" : "#101226") : (aero ? "#a9d9fd" : "#e6eeff"));
    if (native)
        base.setAlpha(aero ? 119 : 145);
    p.fillRect(rect, base);
    p.setCompositionMode(QPainter::CompositionMode_SourceOver);
    if (aero) {
        // Long diagonal reflections and a bright beveled edge, without acrylic grain.
        QLinearGradient glint(0, 0, rect.width()*.81, rect.height()*.37);
        glint.setSpread(QGradient::ReflectSpread);
        for (auto stop : {0., .14, .26, .32, .37, .45, .76, .83, 1.})
            glint.setColorAt(stop, QColor(255,255,255,
                stop == .26 || stop == .37 || stop == .76 ? (dark ? 37 : 99) : 0));
        p.fillRect(rect, glint);
        QLinearGradient bevel(0, 0, 0, 94);
        bevel.setColorAt(0, QColor(255,255,255,165));
        bevel.setColorAt(.09, QColor(255,255,255,55));
        bevel.setColorAt(.48, QColor(255,255,255,18));
        bevel.setColorAt(.5, QColor(23,108,171,42));
        bevel.setColorAt(1, Qt::transparent);
        p.fillRect(rect, bevel);
        p.setPen(QColor(255,255,255,190));
        p.drawRect(rect.adjusted(1,1,-2,-2));
        return;
    }

    // Soft overlapping pools of colour supply contrast under the clear controls.
    auto glow = [&](double x, double y, double radius, QColor color, int opacity) {
        QRadialGradient gradient(rect.width()*x, rect.height()*y, rect.width()*radius);
        color.setAlpha(opacity);
        gradient.setColorAt(0, color);
        color.setAlpha(0);
        gradient.setColorAt(1, color);
        p.fillRect(rect, gradient);
    };
    glow(.04, .12, .65, "#50cfff", 135);
    glow(.93, .25, .56, "#a495ff", 128);
    glow(.30, .99, .54, "#ff9cae", 105);
    glow(.93, .97, .56, "#5adbd2", 130);
}

} // namespace uitheme
