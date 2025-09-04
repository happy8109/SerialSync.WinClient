using System.IO.Ports;

namespace SerialSync.WinClient.Infrastructure
{
    internal static class SerialMapping
    {
        public static Parity ToParity(string parity)
        {
            string p = (parity ?? "none").ToLowerInvariant();
            if (p == "even") return Parity.Even;
            if (p == "odd") return Parity.Odd;
            if (p == "mark") return Parity.Mark;
            if (p == "space") return Parity.Space;
            return Parity.None;
        }

        public static int ToStopBitsInt(int stopBits)
        {
            return stopBits == 2 ? 2 : 1;
        }
    }
}


