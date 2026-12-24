#pragma once
#include <stdint.h>
#ifdef _WIN32
#ifdef atpet_core_EXPORTS
#define AP_API __declspec(dllexport)
#else
#define AP_API __declspec(dllimport)
#endif
#else
#define AP_API __attribute__((visibility("default")))
#endif

#ifdef __cplusplus
extern "C" {
#endif
// One caller-owned state per pet, in physical pixels and seconds.
typedef struct {
    double x, y, velocity_y, frame_phase;
    int32_t direction, frame;
} ap_motion;

AP_API int32_t ap_abi(void);
AP_API int32_t ap_step(ap_motion *state, double seconds, double max_x, double max_y,
                       double speed, double gravity, int32_t frames, int32_t fps);
#ifdef __cplusplus
}
#endif
