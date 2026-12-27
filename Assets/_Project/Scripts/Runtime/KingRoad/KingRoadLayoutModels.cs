namespace Aoqi.Runtime.UI
{
    // Generated from KingRoadNewConf.as alongside the calibrated sprite rectangles.
    internal sealed class KingRoadLayout
    {
        public KingRoadGuarder[] Guarders { get; set; }
        public KingRoadNode[] Nodes { get; set; }
    }

    internal sealed class KingRoadGuarder
    {
        public int OfficialPetId { get; set; }
        public string Name { get; set; }
        public string Place { get; set; }
        public string FormationDesc { get; set; }
        public string Portrait { get; set; }
        public int EggId { get; set; }
        public string Egg { get; set; }
        public string Face { get; set; }
        public int Power { get; set; }
        // Preview only. Stage B will supply the actual economy and enemies.
        public int Cost { get; set; }
        public int Reward { get; set; }
    }

    internal sealed class KingRoadNode
    {
        public string Screen { get; set; }
        public int Layer { get; set; } = 1;
        public int X { get; set; }
        public int Y { get; set; }
        public int W { get; set; }
        public int H { get; set; }
        public string Png { get; set; }
        public string Label { get; set; }
        public int PlateHeight { get; set; }
        public bool DarkInk { get; set; }
        public int Size { get; set; }
        public string Action { get; set; }
        public int Index { get; set; }
    }
}
