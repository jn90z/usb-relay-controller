// Native Windows HID transport. Compiled by Windows PowerShell 5.1 Add-Type.
// No external runtime, native DLL, or vendor library is distributed.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace UsbRelay
{
    public sealed class RelayState
    {
        public string BoardId { get; private set; }
        public byte Mask { get; private set; }
        public string RawReportHex { get; private set; }

        internal RelayState(string boardId, byte mask, byte[] raw)
        {
            BoardId = boardId;
            Mask = mask;
            RawReportHex = BitConverter.ToString(raw).Replace('-', ' ');
        }

        public bool IsOn(int channel)
        {
            if (channel < 1 || channel > 8) throw new ArgumentOutOfRangeException("channel");
            return (Mask & (1 << (channel - 1))) != 0;
        }
    }

    public static class Protocol
    {
        public const int ReportSize = 9;
        public const ushort VendorId = 0x16C0;
        public const ushort ProductId = 0x05DF;

        public static int ChannelCount(ushort vid, ushort pid, string manufacturer, string product, int featureLength)
        {
            if (vid != VendorId || pid != ProductId || featureLength != ReportSize)
                return 0;
            if (!String.Equals(manufacturer, "www.dcttech.com", StringComparison.OrdinalIgnoreCase) &&
                !String.Equals(manufacturer, "dcttech.com", StringComparison.OrdinalIgnoreCase) &&
                !String.Equals(manufacturer, "dcttech", StringComparison.OrdinalIgnoreCase))
                return 0;
            Match m = Regex.Match(product ?? "", @"\AUSBRelay([1248])\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            return m.Success ? Int32.Parse(m.Groups[1].Value) : 0;
        }

        private static void CheckCount(int count)
        {
            if (count != 1 && count != 2 && count != 4 && count != 8)
                throw new ArgumentOutOfRangeException("count");
        }

        public static RelayState Decode(byte[] report, int count)
        {
            CheckCount(count);
            if (report == null || report.Length != ReportSize || report[0] != 0)
                throw new InvalidOperationException("Unexpected feature report size or report ID.");
            for (int i = 1; i <= 5; ++i)
                if (report[i] < 0x21 || report[i] > 0x7E)
                    throw new InvalidOperationException("Unexpected board identifier: " + BitConverter.ToString(report));
            if ((report[8] & ~((1 << count) - 1)) != 0)
                throw new InvalidOperationException("Status has bits outside advertised channel count.");
            return new RelayState(Encoding.ASCII.GetString(report, 1, 5), report[8], report);
        }

        public static byte[] ChannelCommand(int channel, bool on, int count)
        {
            CheckCount(count);
            if (channel < 1 || channel > count) throw new ArgumentOutOfRangeException("channel");
            byte[] report = new byte[ReportSize];
            report[1] = on ? (byte)0xFF : (byte)0xFD;
            report[2] = (byte)channel;
            return report;
        }

        public static byte[] AllOffCommand()
        {
            byte[] report = new byte[ReportSize];
            report[1] = 0xFC;
            return report;
        }
    }

    // Only this interface is mocked in tests. It is not a public raw-command CLI.
    internal interface IFeatureTransport : IDisposable
    {
        byte[] Read();
        void Write(byte[] report);
    }

    internal sealed class RelaySession : IDisposable
    {
        private readonly IFeatureTransport transport;
        private readonly int count;
        private readonly bool writable;
        private readonly string identity;
        private bool disposed;

        internal RelaySession(IFeatureTransport transport, int count, bool writable)
        {
            this.transport = transport;
            this.count = count;
            this.writable = writable;
            try { identity = Protocol.Decode(transport.Read(), count).BoardId; }
            catch { transport.Dispose(); throw; }
        }

        public RelayState Read()
        {
            if (disposed) throw new ObjectDisposedException("RelaySession");
            RelayState state = Protocol.Decode(transport.Read(), count);
            if (!String.Equals(state.BoardId, identity, StringComparison.Ordinal))
                throw new InvalidOperationException("Board identity changed; stop and rescan.");
            return state;
        }

        private void VerifyWriteAuthorization(string expectedId)
        {
            if (!writable) throw new InvalidOperationException("Session is read-only.");
            if (!String.Equals(expectedId, identity, StringComparison.Ordinal))
                throw new InvalidOperationException("Board ID does not match the explicitly supplied identifier.");
        }

        internal RelayState Set(int channel, bool on, string expectedId)
        {
            byte[] report = Protocol.ChannelCommand(channel, on, count);
            VerifyWriteAuthorization(expectedId);
            RelayState before = Read();
            int bit = 1 << (channel - 1);
            int expected = on ? before.Mask | bit : before.Mask & ~bit;
            return Apply(report, expected);
        }

        internal RelayState AllOff(string expectedId)
        {
            VerifyWriteAuthorization(expectedId);
            Read();
            return Apply(Protocol.AllOffCommand(), 0);
        }

        private RelayState Apply(byte[] report, int expected)
        {
            // A failed API call may already have affected hardware; never retry writes.
            try
            {
                transport.Write(report);
                for (int i = 0; i < 4; ++i)
                {
                    Thread.Sleep(50);
                    RelayState state = Read();
                    if (state.Mask == expected) return state;
                }
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("Command outcome uncertain; inspect the board and read status. " + ex.Message, ex);
            }
            throw new InvalidOperationException("Command not verified; inspect the board and read status.");
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            transport.Dispose();
        }
    }

    public sealed class DeviceInfo
    {
        internal string Path { get; set; }
        public string Selector { get; internal set; }
        public string VID { get; internal set; }
        public string PID { get; internal set; }
        public string Manufacturer { get; internal set; }
        public string Product { get; internal set; }
        public string UsbSerial { get; internal set; }
        public int FeatureReportLength { get; internal set; }
        public int ChannelCount { get; internal set; }
        public string Diagnostic { get; internal set; }
    }

    public sealed class DeviceStatus
    {
        public DeviceInfo Device { get; private set; }
        public RelayState State { get; private set; }
        internal DeviceStatus(DeviceInfo device, RelayState state) { Device = device; State = state; }
    }

    public static class Controller
    {
        public static DeviceInfo[] Scan() { return NativeHid.Scan(); }

        private static DeviceStatus Execute(string selector, string boardId, int channel, bool on, int operation, bool confirmed)
        {
            if (String.IsNullOrEmpty(selector)) throw new ArgumentException("An exact device selector is required.");
            if (operation != 0 && (!confirmed || !Regex.IsMatch(boardId ?? "", @"\A[!-~]{5}\z")))
                throw new InvalidOperationException("Supply the exact five-character board ID and unloaded bench confirmation.");
            DeviceInfo device;
            var transport = NativeHid.Open(selector, operation != 0, out device);
            using (var session = new RelaySession(transport, device.ChannelCount, operation != 0))
            {
                RelayState result = operation == 0 ? session.Read() :
                    operation == 1 ? session.Set(channel, on, boardId) : session.AllOff(boardId);
                return new DeviceStatus(device, result);
            }
        }

        public static DeviceStatus Status(string selector) { return Execute(selector, null, 0, false, 0, false); }
        public static DeviceStatus Set(string selector, string boardId, int channel, bool on, bool confirmUnloaded)
        {
            if (channel < 1 || channel > 8) throw new ArgumentOutOfRangeException("channel");
            return Execute(selector, boardId, channel, on, 1, confirmUnloaded);
        }
        public static DeviceStatus AllOff(string selector, string boardId, bool confirmUnloaded)
        {
            return Execute(selector, boardId, 0, false, 2, confirmUnloaded);
        }
    }

    internal static class NativeHid
    {
        private const uint Present = 2, DeviceInterface = 0x10;
        private const uint GenericRead = 0x80000000, GenericWrite = 0x40000000;
        private const uint ShareReadWrite = 3, OpenExisting = 3;
        private const int InsufficientBuffer = 122, NoMoreItems = 259;
        private const int HidpSuccess = 0x00110000;

        [StructLayout(LayoutKind.Sequential)]
        private struct InterfaceData
        {
            public int Size;
            public Guid InterfaceClassGuid;
            public uint Flags;
            public UIntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Attributes
        {
            public int Size;
            public ushort Vendor, Product, Version;
        }

        // HIDP_CAPS is 64 bytes (32 USHORTs), with FeatureReportByteLength at offset 8.
        [StructLayout(LayoutKind.Explicit, Size = 64)]
        private struct Caps
        {
            [FieldOffset(8)] public ushort FeatureReportByteLength;
        }

        [DllImport("hid.dll", ExactSpelling = true)]
        private static extern void HidD_GetHidGuid(out Guid hidGuid);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        private static extern IntPtr SetupDiGetClassDevsW(ref Guid classGuid, IntPtr enumerator, IntPtr parent, uint flags);

        [DllImport("setupapi.dll", ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr devInfo, ref Guid guid, uint index, ref InterfaceData data);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetupDiGetDeviceInterfaceDetailW(IntPtr set, ref InterfaceData data, IntPtr detail, int size, out int required, IntPtr devInfo);

        [DllImport("setupapi.dll", ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);

        [DllImport("hid.dll", ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_GetAttributes(SafeFileHandle device, ref Attributes attributes);

        [DllImport("hid.dll", ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_GetManufacturerString(SafeFileHandle device, [Out] byte[] buffer, int length);

        [DllImport("hid.dll", ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_GetProductString(SafeFileHandle device, [Out] byte[] buffer, int length);

        [DllImport("hid.dll", ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_GetSerialNumberString(SafeFileHandle device, [Out] byte[] buffer, int length);

        [DllImport("hid.dll", ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_GetPreparsedData(SafeFileHandle device, out IntPtr preparsed);

        [DllImport("hid.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_FreePreparsedData(IntPtr preparsed);

        [DllImport("hid.dll", ExactSpelling = true)]
        private static extern int HidP_GetCaps(IntPtr preparsed, out Caps caps);

        [DllImport("hid.dll", ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_GetFeature(SafeFileHandle device, [In, Out] byte[] buffer, int length);

        [DllImport("hid.dll", ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_SetFeature(SafeFileHandle device, [In] byte[] buffer, int length);

        private static Exception NativeError(string operation, int error)
        {
            return new Win32Exception(error, operation + ": " + new Win32Exception(error).Message);
        }

        private static List<string> Paths()
        {
            Guid guid;
            HidD_GetHidGuid(out guid);
            IntPtr set = SetupDiGetClassDevsW(ref guid, IntPtr.Zero, IntPtr.Zero, Present | DeviceInterface);
            if (set == new IntPtr(-1)) throw NativeError("Enumerate HID class", Marshal.GetLastWin32Error());
            var paths = new List<string>();
            try
            {
                for (uint i = 0; ; i++)
                {
                    var data = new InterfaceData { Size = Marshal.SizeOf(typeof(InterfaceData)) };
                    if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, i, ref data))
                    {
                        int error = Marshal.GetLastWin32Error();
                        if (error == NoMoreItems) break;
                        throw NativeError("Enumerate HID interface", error);
                    }
                    int required;
                    bool unexpected = SetupDiGetDeviceInterfaceDetailW(set, ref data, IntPtr.Zero, 0, out required, IntPtr.Zero);
                    int probeError = Marshal.GetLastWin32Error();
                    if (unexpected || probeError != InsufficientBuffer || required < 8 || required > 65536)
                        throw new InvalidOperationException("Unexpected HID interface detail size (Win32 " + probeError + ").");
                    IntPtr detail = Marshal.AllocHGlobal(required);
                    try
                    {
                        // SP_DEVICE_INTERFACE_DETAIL_DATA_W: cbSize is 8 on x64, 6 on x86; DevicePath starts at byte 4.
                        Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
                        int returned;
                        if (!SetupDiGetDeviceInterfaceDetailW(set, ref data, detail, required, out returned, IntPtr.Zero))
                            throw NativeError("Get HID interface path", Marshal.GetLastWin32Error());
                        string path = Marshal.PtrToStringUni(IntPtr.Add(detail, 4));
                        if (!String.IsNullOrEmpty(path)) paths.Add(path);
                    }
                    finally { Marshal.FreeHGlobal(detail); }
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
            return paths;
        }

        private static SafeFileHandle OpenHandle(string path, uint access)
        {
            var handle = CreateFileW(path, access, ShareReadWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
            if (handle.IsInvalid)
            {
                int error = Marshal.GetLastWin32Error();
                handle.Dispose();
                throw NativeError("Open HID interface", error);
            }
            return handle;
        }

        private delegate bool DescriptorReader(SafeFileHandle handle, byte[] buffer, int length);

        private static string Descriptor(SafeFileHandle handle, DescriptorReader reader)
        {
            byte[] buffer = new byte[512];
            if (!reader(handle, buffer, buffer.Length)) return "";
            string result = Encoding.Unicode.GetString(buffer);
            int nul = result.IndexOf('\0');
            return nul >= 0 ? result.Substring(0, nul) : result;
        }

        private static int FeatureLength(SafeFileHandle handle)
        {
            IntPtr data;
            if (!HidD_GetPreparsedData(handle, out data))
                throw NativeError("Read HID capabilities", Marshal.GetLastWin32Error());
            try
            {
                Caps caps;
                if (HidP_GetCaps(data, out caps) != HidpSuccess)
                    throw new InvalidOperationException("HidP_GetCaps failed.");
                return caps.FeatureReportByteLength;
            }
            finally { HidD_FreePreparsedData(data); }
        }

        private static string Selector(string path)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(path.ToUpperInvariant())))
                    .Replace("-", "").Substring(0, 16).ToLowerInvariant();
        }

        private static DeviceInfo Describe(string path, SafeFileHandle handle)
        {
            var attrs = new Attributes { Size = Marshal.SizeOf(typeof(Attributes)) };
            if (!HidD_GetAttributes(handle, ref attrs))
                throw NativeError("Read HID attributes", Marshal.GetLastWin32Error());
            string manufacturer = Descriptor(handle, HidD_GetManufacturerString);
            string product = Descriptor(handle, HidD_GetProductString);
            int length = FeatureLength(handle);
            int count = Protocol.ChannelCount(attrs.Vendor, attrs.Product, manufacturer, product, length);
            return new DeviceInfo
            {
                Path = path, Selector = Selector(path), VID = attrs.Vendor.ToString("X4"), PID = attrs.Product.ToString("X4"),
                Manufacturer = manufacturer, Product = product, UsbSerial = Descriptor(handle, HidD_GetSerialNumberString),
                FeatureReportLength = length, ChannelCount = count,
                Diagnostic = count > 0 ? "DCTTech-compatible candidate" : "Unsupported descriptors or feature report length"
            };
        }

        internal static DeviceInfo[] Scan()
        {
            var devices = new List<DeviceInfo>();
            foreach (string path in Paths())
            {
                // Avoid opening unrelated HID devices. VID/PID alone never authorizes commands.
                if (!Regex.IsMatch(path, @"vid_16c0&pid_05df(?:[&#]|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                    continue;
                try
                {
                    using (var handle = OpenHandle(path, 0))
                        devices.Add(Describe(path, handle));
                }
                catch (Exception ex)
                {
                    devices.Add(new DeviceInfo
                    {
                        Path = path, Selector = Selector(path), VID = "16C0", PID = "05DF",
                        Diagnostic = "Descriptor probe failed: " + ex.Message
                    });
                }
            }
            devices.Sort((a, b) => String.CompareOrdinal(a.Selector, b.Selector));
            return devices.ToArray();
        }

        internal static IFeatureTransport Open(string selector, bool writable, out DeviceInfo device)
        {
            DeviceInfo selected = null;
            foreach (DeviceInfo candidate in Scan())
            {
                if (!String.Equals(candidate.Selector, selector, StringComparison.OrdinalIgnoreCase)) continue;
                if (selected != null) throw new InvalidOperationException("Device selector is ambiguous.");
                selected = candidate;
            }
            if (selected == null || selected.ChannelCount == 0)
                throw new InvalidOperationException("Device missing or unsupported; run Scan and identify-usb.ps1.");
            var handle = OpenHandle(selected.Path, writable ? GenericRead | GenericWrite : GenericRead);
            try
            {
                // Revalidate descriptors on the very handle that will be used for reports.
                device = Describe(selected.Path, handle);
                if (device.ChannelCount == 0 || device.ChannelCount != selected.ChannelCount ||
                    !String.Equals(device.Product, selected.Product, StringComparison.OrdinalIgnoreCase) ||
                    !String.Equals(device.Manufacturer, selected.Manufacturer, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Device identity changed; stop and rescan.");
                return new NativeTransport(handle, writable);
            }
            catch { handle.Dispose(); throw; }
        }

        private sealed class NativeTransport : IFeatureTransport
        {
            private readonly SafeFileHandle handle;
            private readonly bool writable;
            internal NativeTransport(SafeFileHandle handle, bool writable)
            {
                this.handle = handle;
                this.writable = writable;
            }

            public byte[] Read()
            {
                byte[] report = new byte[Protocol.ReportSize];
                if (!HidD_GetFeature(handle, report, report.Length))
                    throw NativeError("HidD_GetFeature", Marshal.GetLastWin32Error());
                return report;
            }

            public void Write(byte[] report)
            {
                if (!writable || report == null || report.Length != Protocol.ReportSize || report[0] != 0)
                    throw new InvalidOperationException("Invalid feature write.");
                if (!HidD_SetFeature(handle, report, report.Length))
                    throw NativeError("HidD_SetFeature", Marshal.GetLastWin32Error());
            }

            public void Dispose() { handle.Dispose(); }
        }
    }
}
