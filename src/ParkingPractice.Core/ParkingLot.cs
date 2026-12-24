namespace ParkingPractice.Core;

/// <summary>当たる物の種類。</summary>
public enum ObstacleKind
{
    /// <summary>駐車している車。</summary>
    Car,

    /// <summary>壁。</summary>
    Wall,
}

/// <summary>当たる物。</summary>
public readonly record struct Obstacle(ObstacleKind Kind, Box Box);

/// <summary>練習する駐車場の配置。</summary>
/// <param name="Slot">目標の枠。向きは、駐車したときに車の前が向くべき方向。</param>
/// <param name="Slots">線を引くすべての枠。</param>
/// <param name="Obstacles">当たる物。</param>
/// <param name="Start">車の開始位置。</param>
public sealed record ParkingLot(Box Slot, IReadOnlyList<Box> Slots, IReadOnlyList<Obstacle> Obstacles, Pose Start)
{
    /// <summary>枠の幅。</summary>
    public const double SlotWidth = 2.5;

    /// <summary>枠の奥行。</summary>
    public const double SlotDepth = 5;

    /// <summary>通路の幅。</summary>
    public const double AisleWidth = 6;

    private const double HalfExtent = 13.75;
    private const double WallThickness = 0.3;
    private const double RearGap = 0.6;

    /// <summary>バック駐車の駐車場を作る。通路を東へ進み、右側の枠へ後ろ向きに入れる。</summary>
    public static ParkingLot CreateReverse(VehicleSpec vehicle)
    {
        var slots = Enumerable.Range(-5, 11)
            .Select(i => new Box(new Point(i * SlotWidth, -SlotDepth / 2), SlotDepth, SlotWidth, 0))
            .ToArray();
        var target = slots[5];

        // 両隣と、少し離れた枠に車を置く。離れた枠の空きは、周りの見え方に変化を付けるため。
        var cars = new[] { 1, 2, 4, 6, 7, 9 }
            .Select(i => new Obstacle(
                ObstacleKind.Car, new Box(slots[i].Center, vehicle.Length, vehicle.Width, i % 3 == 0 ? Math.PI : 0)));

        var rear = -SlotDepth - RearGap;
        var depth = AisleWidth - rear;
        var walls = new[]
        {
            new Box(new Point(0, AisleWidth + (WallThickness / 2)), WallThickness, 2 * HalfExtent, 0),
            new Box(new Point(0, rear - (WallThickness / 2)), WallThickness, 2 * HalfExtent, 0),
            new Box(new Point(-HalfExtent - (WallThickness / 2), (AisleWidth + rear) / 2), depth, WallThickness, 0),
            new Box(new Point(HalfExtent + (WallThickness / 2), (AisleWidth + rear) / 2), depth, WallThickness, 0),
        }.Select(box => new Obstacle(ObstacleKind.Wall, box));

        return new ParkingLot(target, slots, [.. cars, .. walls], new Pose(new Point(-8, 3.6), Math.PI / 2));
    }
}
