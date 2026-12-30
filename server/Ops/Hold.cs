namespace XpServer
{
    /// <summary>Ops hold and release: one user of the machine at a time (Core/Holds.cs).</summary>
    public static class HoldOps
    {
        [Op("hold")]
        static J Hold(Conn c, Req r) { return Holds.Hold(r); }

        [Op("release")]
        static J Release(Conn c, Req r) { return Holds.Release(r); }
    }
}
