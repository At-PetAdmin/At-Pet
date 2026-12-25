using System.Text;

namespace AtPet.Bridge.Hooks;

/// <summary>Reads the payload without trusting the Agent to ever close the pipe.</summary>
internal static class HookInput
{
    static readonly TimeSpan IdleLimit = TimeSpan.FromSeconds(2);
    const int MaximumBytes = 1 << 20;

    /// <returns>What arrived before the end of the input or two silent seconds.</returns>
    /// <exception cref="InvalidDataException">The payload is too large to be worth parsing.</exception>
    public static async Task<string> ReadAsync(Stream input, TimeProvider time)
    {
        using var received = new MemoryStream();
        byte[] buffer = new byte[16 * 1024];
        try
        {
            // Task.Run because a console stream may block inside ReadAsync, where no timeout could reach it.
            while (await Task.Run(() => input.Read(buffer)).WaitAsync(IdleLimit, time) is > 0 and var count)
            {
                received.Write(buffer, 0, count);
                if (received.Length > MaximumBytes) throw new InvalidDataException("the hook payload is larger than 1 MiB");
            }
        }
        catch (Exception problem) when (problem is TimeoutException or IOException)
        {
            // Whatever arrived may be complete.
        }
        return Encoding.UTF8.GetString(received.GetBuffer(), 0, (int)received.Length);
    }
}
