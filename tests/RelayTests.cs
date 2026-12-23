// No physical hardware is opened by these regression tests.
using System;
using UsbRelay;

namespace UsbRelay.Tests
{
    public static class RelayTests
    {
        private sealed class Fake : IFeatureTransport
        {
            internal string Id = "AB123";
            internal byte Mask;
            internal int Writes;
            internal bool Closed, Stale, FailWrite, BadReport, FailReadAfterWrite;
            public byte[] Read()
            {
                if (Closed) throw new ObjectDisposedException("Fake");
                if (FailReadAfterWrite && Writes > 0) throw new InvalidOperationException("Disconnected");
                if (BadReport) return new byte[] { 0, 1 };
                byte[] b = new byte[9];
                System.Text.Encoding.ASCII.GetBytes(Id).CopyTo(b, 1);
                b[8] = Mask;
                return b;
            }
            public void Write(byte[] b)
            {
                Writes++;
                if (FailWrite) throw new InvalidOperationException("Write failed");
                if (Stale) return;
                if (b[1] == 0xFF) Mask = (byte)(Mask | (1 << (b[2] - 1)));
                else if (b[1] == 0xFD) Mask = (byte)(Mask & ~(1 << (b[2] - 1)));
                else if (b[1] == 0xFC) Mask = 0;
                else throw new InvalidOperationException("Unknown command");
            }
            public void Dispose() { Closed = true; }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }
        private static void Reject(Action action)
        {
            try { action(); }
            catch (ArgumentException) { return; }
            catch (InvalidOperationException) { return; }
            throw new Exception("Expected operation to be rejected.");
        }
        private static string Hex(byte[] b) { return BitConverter.ToString(b); }

        public static int Run()
        {
            Action[] tests = {
                () => Assert(Hex(Protocol.ChannelCommand(8, true, 8)) == "00-FF-08-00-00-00-00-00-00", "On frame"),
                () => Assert(Hex(Protocol.ChannelCommand(1, false, 8)) == "00-FD-01-00-00-00-00-00-00", "Off frame"),
                () => Assert(Hex(Protocol.AllOffCommand()) == "00-FC-00-00-00-00-00-00-00", "All-off frame"),
                () => Reject(() => Protocol.ChannelCommand(9, true, 8)),
                () => Reject(() => Protocol.ChannelCommand(0, true, 8)),
                () => Reject(() => Protocol.ChannelCommand(2, true, 1)),
                () => Reject(() => Protocol.Decode(new byte[] {0}, 8)),
                () => Reject(() => Protocol.Decode(new byte[] {1,65,66,49,50,51,0,0,0}, 8)),
                () => Reject(() => Protocol.Decode(new byte[] {0,0,66,49,50,51,0,0,0}, 8)),
                () => Reject(() => Protocol.Decode(new byte[] {0,65,66,49,50,51,0,0,128}, 4)),
                () => {
                    RelayState s = Protocol.Decode(new byte[] {0,65,66,49,50,51,0,0,129}, 8);
                    Assert(s.BoardId == "AB123" && s.IsOn(1) && s.IsOn(8) && !s.IsOn(2), "Status decode");
                },
                () => Assert(Protocol.ChannelCount(0x16C0, 0x05DF, "www.dcttech.com", "USBRelay8", 9) == 8, "Valid identity"),
                () => Assert(Protocol.ChannelCount(0x16C0, 0x05DF, "unknown", "USBRelay8", 9) == 0, "Reject unknown manufacturer"),
                () => Assert(Protocol.ChannelCount(0x16C0, 0x05DF, "www.dcttech.com", "Keyboard", 9) == 0, "Reject unrelated HID"),
                () => Assert(Protocol.ChannelCount(0x16C0, 0x05DF, "www.dcttech.com", "USBRelay8", 8) == 0, "Reject unexpected report length"),
                () => Assert(Protocol.ChannelCount(0x1234, 0x05DF, "www.dcttech.com", "USBRelay8", 9) == 0, "Reject wrong VID"),
                () => {
                    var f = new Fake();
                    using (var s = new RelaySession(f, 8, false))
                    {
                        Assert(s.Read().Mask == 0, "Status should be read-only");
                        Reject(() => s.Set(1, true, "AB123"));
                    }
                    Assert(f.Closed && f.Writes == 0, "Read-only session opened no writes");
                },
                () => {
                    var f = new Fake();
                    using (var s = new RelaySession(f, 8, true))
                    {
                        Assert(s.Set(8, true, "AB123").Mask == 128, "Set channel 8");
                        Assert(s.Set(1, true, "AB123").Mask == 129, "Preserve unrelated channel");
                        Assert(s.Set(8, false, "AB123").Mask == 1, "Clear selected channel");
                        Assert(s.AllOff("AB123").Mask == 0, "All off");
                    }
                    Assert(f.Writes == 4 && f.Closed, "Write count / disposal");
                },
                () => {
                    var f = new Fake();
                    using (var s = new RelaySession(f, 8, true)) Reject(() => s.Set(1, true, "wrong"));
                    Assert(f.Writes == 0, "Wrong board ID must block write");
                },
                () => {
                    var f = new Fake();
                    using (var s = new RelaySession(f, 8, true))
                    {
                        f.Id = "NEWID";
                        Reject(() => s.AllOff("AB123"));
                    }
                    Assert(f.Writes == 0, "Changed identity must block write");
                },
                () => {
                    var f = new Fake { BadReport = true };
                    Reject(() => new RelaySession(f, 8, true));
                    Assert(f.Closed && f.Writes == 0, "Failed initial report must close");
                },
                () => {
                    var f = new Fake { Stale = true };
                    using (var s = new RelaySession(f, 8, true)) Reject(() => s.Set(1, true, "AB123"));
                    Assert(f.Writes == 1, "Never resend unverified command");
                },
                () => {
                    var f = new Fake { FailWrite = true };
                    using (var s = new RelaySession(f, 8, true)) Reject(() => s.Set(1, true, "AB123"));
                    Assert(f.Writes == 1, "Never resend failed command");
                },
                () => {
                    var f = new Fake { FailReadAfterWrite = true };
                    using (var s = new RelaySession(f, 8, true)) Reject(() => s.Set(1, true, "AB123"));
                    Assert(f.Writes == 1, "Never resend after failed readback");
                },
                () => Reject(() => Controller.Set("abc", "AB123", 1, true, false)),
                () => Reject(() => Controller.AllOff("abc", "wrong-id", true))
            };
            for (int i = 0; i < tests.Length; i++)
            {
                try { tests[i](); }
                catch (Exception ex) { throw new Exception("Test " + (i + 1) + " failed: " + ex.Message, ex); }
            }
            return tests.Length;
        }
    }
}
