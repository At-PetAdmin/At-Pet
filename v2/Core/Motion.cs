using System.Runtime.InteropServices;

namespace AtPet;

[StructLayout(LayoutKind.Sequential)]
public struct Motion
{
    public double X, Y, VelocityY, Phase;
    public int Direction, Frame;

    [DllImport("atpet_core", EntryPoint = "ap_abi", CallingConvention = CallingConvention.Cdecl)]
    public static extern int Abi();

    [DllImport("atpet_core", EntryPoint = "ap_step", CallingConvention = CallingConvention.Cdecl)]
    private static extern int Step(ref Motion state, double seconds, double width, double height,
        double speed, double gravity, int frames, int fps);

    public void Advance(double elapsed, double width, double height, double speed, double gravity, int frames, int fps)
    {
        if (Step(ref this, elapsed, width, height, speed, gravity, frames, fps) != 1)
            throw new ArgumentOutOfRangeException(nameof(elapsed), "Invalid motion parameters");
    }
}
