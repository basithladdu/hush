# Gives the test machine a bigger screen with the highest scaling Windows allows on it, like a laptop.
param([int]$Width = 1920, [int]$Height = 1080)
$ErrorActionPreference = 'Stop'
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class Display
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
        public short SpecVersion, DriverVersion, Size, DriverExtra; public int Fields, X, Y, Orientation, FixedOutput;
        public short Color, Duplex, YResolution, TTOption, Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Form;
        public short LogPixels; public int BitsPerPel, Width, Height, Flags, Frequency, R1, R2, R3, R4, R5, R6, R7, R8;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string device, int mode, ref DEVMODE to);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettings(ref DEVMODE to, int flags);
    [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(int flags, out int paths, out int modes);
    [DllImport("user32.dll")] static extern int QueryDisplayConfig(int flags, ref int paths, byte[] path, ref int modes, byte[] mode, IntPtr topology);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(int[] packet);
    [DllImport("user32.dll")] static extern int DisplayConfigSetDeviceInfo(int[] packet);

    public static int Resize(int width, int height)
    {
        var mode = new DEVMODE { Size = (short)Marshal.SizeOf(typeof(DEVMODE)) };
        EnumDisplaySettings(null, -1, ref mode);
        mode.Width = width; mode.Height = height; mode.Fields = 0x80000 | 0x100000;
        return ChangeDisplaySettings(ref mode, 1);
    }

    /// What the Settings app does when you pick a scale. Returns the percentage.
    public static int ScaleUp()
    {
        int paths, modes;
        GetDisplayConfigBufferSizes(2, out paths, out modes);
        byte[] path = new byte[72 * paths], mode = new byte[64 * modes];
        int error = QueryDisplayConfig(2, ref paths, path, ref modes, mode, IntPtr.Zero);
        if (error != 0) throw new Exception("QueryDisplayConfig " + error);
        int low = BitConverter.ToInt32(path, 0), high = BitConverter.ToInt32(path, 4), id = BitConverter.ToInt32(path, 8);
        var get = new[] { -3, 32, low, high, id, 0, 0, 0 };
        error = DisplayConfigGetDeviceInfo(get);
        if (error != 0) throw new Exception("reading the scale " + error);
        error = DisplayConfigSetDeviceInfo(new[] { -4, 24, low, high, id, get[7] });
        if (error != 0) throw new Exception("setting the scale " + error);
        return new[] { 100, 125, 150, 175, 200, 225, 250, 300, 350, 400, 450, 500 }[get[7] - get[5]];
    }
}
'@
$result = [Display]::Resize($Width, $Height)
if ($result -ne 0) { throw "no ${Width}x$Height screen: $result" }
Start-Sleep 2
Write-Host "screen ${Width}x$Height at $([Display]::ScaleUp())%"
Start-Sleep 2
