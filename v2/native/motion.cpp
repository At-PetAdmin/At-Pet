#include "motion.h"
#include <algorithm>
#include <cmath>

static_assert(sizeof(ap_motion) == 40);
int32_t ap_abi() { return 1; }

int32_t ap_step(ap_motion *s, double dt, double width, double height,
                double speed, double gravity, int32_t count, int32_t fps) {
    if (!s || !std::isfinite(dt) || dt < 0 || count < 1 || count > 256 || fps < 1 || fps > 30 ||
        !(width >= 0 && width <= 1e7 && height >= 0 && height <= 1e7) ||
        !(speed >= 0 && speed <= 1e5 && gravity >= 0 && gravity <= 1e6) ||
        !std::isfinite(s->x) || !std::isfinite(s->y) || !std::isfinite(s->velocity_y) ||
        !(s->frame_phase >= 0 && s->frame_phase < 1) || s->frame < 0 || s->frame > 255)
        return 0;

    // Discard suspend time; preserve fractional frames between timer callbacks.
    dt = std::min(dt, 0.25);
    double ticks = s->frame_phase + dt * fps;
    s->frame_phase = ticks - std::floor(ticks);
    s->frame = (s->frame + static_cast<int>(ticks)) % count;
    s->direction = s->direction < 0 ? -1 : 1;
    s->x = std::clamp(s->x + dt * speed * s->direction, 0.0, width);
    if (s->x <= 0) s->direction = 1;
    if (s->x >= width) s->direction = -1;
    if (!gravity) s->velocity_y = 0;
    s->y = std::clamp(s->y + dt * (s->velocity_y + gravity * dt / 2), 0.0, height);
    s->velocity_y = s->y >= height ? 0 : s->velocity_y + gravity * dt;
    return 1;
}
