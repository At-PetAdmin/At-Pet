#include "motion.h"
#include <cmath>

int main() {
    ap_motion s{99, 0, 0, 0, 1, 0};
    if (ap_abi() != 1 || ap_step(nullptr, 0, 0, 0, 0, 0, 1, 1)) return 1;
    if (!ap_step(&s, .125, 100, 20, 20, 256, 4, 8) ||
        s.direction != -1 || s.x != 100 || s.y != 2 || s.frame != 1) return 2;
    for (int i = 0; i < 3; ++i) ap_step(&s, .125, 100, 20, 20, 256, 4, 8);
    if (s.frame != 0 || s.y != 20 || s.velocity_y != 0 || s.x != 92.5) return 3;
    if (ap_step(&s, NAN, 0, 0, 0, 0, 1, 1)) return 4;
    return 0;
}
