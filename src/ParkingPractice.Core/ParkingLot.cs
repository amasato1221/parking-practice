namespace ParkingPractice.Core;

/// <summary>駐車の種類(要件 F-01)。</summary>
public enum ParkingTask
{
    /// <summary>通路と直角の枠へ、後ろ向きに入れる。</summary>
    Reverse,

    /// <summary>通路と直角の枠へ、前向きに入れる。</summary>
    Forward,

    /// <summary>道路の左側で、前後の車の間に入れる。</summary>
    Parallel,
}

/// <summary>難しさ(要件 F-02)。</summary>
public enum Difficulty
{
    /// <summary>枠と通路が広く、隣に車がない。</summary>
    Easy,

    /// <summary>標準の広さで、隣に車がある。</summary>
    Normal,

    /// <summary>枠と通路が狭く、隣に車がある。</summary>
    Hard,
}

/// <summary>当たる物の種類。</summary>
public enum ObstacleKind
{
    /// <summary>駐車している車。</summary>
    Car,

    /// <summary>壁。</summary>
    Wall,

    /// <summary>縁石。</summary>
    Curb,
}

/// <summary>当たる物。</summary>
public readonly record struct Obstacle(ObstacleKind Kind, Box Box);

/// <summary>練習する駐車場の配置。</summary>
/// <param name="Task">駐車の種類。</param>
/// <param name="Difficulty">難しさ。</param>
/// <param name="AisleWidth">通路の幅。</param>
/// <param name="Slot">目標の枠。向きは、駐車したときに車の前が向くべき方向。</param>
/// <param name="Slots">線を引くすべての枠。</param>
/// <param name="Obstacles">当たる物。</param>
/// <param name="Start">車の開始位置。</param>
public sealed record ParkingLot(
    ParkingTask Task,
    Difficulty Difficulty,
    double AisleWidth,
    Box Slot,
    IReadOnlyList<Box> Slots,
    IReadOnlyList<Obstacle> Obstacles,
    Pose Start)
{
    private const double SlotDepth = 5;
    private const double WallThickness = 0.3;

    /// <summary>駐車の種類の名前。</summary>
    public static string NameOf(ParkingTask task) => task switch
    {
        ParkingTask.Reverse => "バック駐車",
        ParkingTask.Forward => "前向き駐車",
        _ => "縦列駐車",
    };

    /// <summary>難しさの名前。</summary>
    public static string NameOf(Difficulty difficulty) => difficulty switch
    {
        Difficulty.Easy => "やさしい",
        Difficulty.Normal => "ふつう",
        _ => "むずかしい",
    };

    /// <summary>駐車場を作る。</summary>
    /// <param name="task">駐車の種類。</param>
    /// <param name="difficulty">難しさ。</param>
    /// <param name="parked">周りに停めておく車。</param>
    public static ParkingLot Create(ParkingTask task, Difficulty difficulty, VehicleSpec parked)
    {
        var aisle = difficulty switch
        {
            Difficulty.Easy => 7,
            Difficulty.Normal => 6,
            _ => 5.5,
        };
        return task == ParkingTask.Parallel
            ? CreateParallel(difficulty, aisle, parked)
            : CreatePerpendicular(task, difficulty, aisle, parked);
    }

    /// <summary>通路の南側に、直角の枠を並べる。車は通路を東へ進み、右側の枠に入れる。</summary>
    private static ParkingLot CreatePerpendicular(
        ParkingTask task, Difficulty difficulty, double aisle, VehicleSpec parked)
    {
        var width = difficulty switch
        {
            Difficulty.Easy => 2.8,
            Difficulty.Normal => 2.5,
            _ => 2.3,
        };
        var slots = Enumerable.Range(-5, 11)
            .Select(i => new Box(new Point(i * width, -SlotDepth / 2), SlotDepth, width, 0))
            .ToArray();
        var half = 5.5 * width;

        // 離れた枠の空きは、周りの見え方に変化を付けるため。やさしい場合は、両隣も空ける。
        int[] parkedAt = difficulty == Difficulty.Easy ? [1, 2, 8, 9] : [1, 2, 4, 6, 7, 9];
        var cars = parkedAt.Select(i => new Obstacle(
            ObstacleKind.Car, new Box(slots[i].Center, parked.Length, parked.Width, i % 3 == 0 ? Math.PI : 0)));

        // 前向き駐車では、曲がる場所を広く取れるよう、通路の左に寄って始める。
        var isForward = task == ParkingTask.Forward;
        var start = isForward
            ? new Point(2.2 - half, aisle - 1.2)
            : new Point(-8, Math.Min(3.6, aisle - 2.2));
        return new ParkingLot(
            task,
            difficulty,
            aisle,
            slots[5] with { Heading = isForward ? Math.PI : 0 },
            slots,
            [.. cars, .. Walls(half, -SlotDepth - 0.6, aisle)],
            new Pose(start, Math.PI / 2));
    }

    /// <summary>道路の北側に、縦に並ぶ枠を置く。車は道路を東へ進み、左側の枠に入れる。</summary>
    private static ParkingLot CreateParallel(Difficulty difficulty, double road, VehicleSpec parked)
    {
        var (length, width) = difficulty switch
        {
            Difficulty.Easy => (7.5, 2.5),
            Difficulty.Normal => (7.0, 2.5),
            _ => (6.0, 2.3),
        };
        var slots = Enumerable.Range(-1, 3)
            .Select(i => new Box(new Point(i * length, road + (width / 2)), length, width, Math.PI / 2))
            .ToArray();
        var cars = difficulty == Difficulty.Easy
            ? []
            : new[] { slots[0], slots[2] }.Select(slot => new Obstacle(
                ObstacleKind.Car, new Box(slot.Center, parked.Length, parked.Width, slot.Heading)));
        var half = (1.5 * length) + 5;
        var curb = new Obstacle(
            ObstacleKind.Curb, new Box(new Point(0, road + width + 0.25), 0.2, 2 * half, 0));
        return new ParkingLot(
            ParkingTask.Parallel,
            difficulty,
            road,
            slots[1],
            slots,
            [.. cars, curb, .. Walls(half, 0, road + width + 2)],
            new Pose(new Point(2.2 - half, road - 1.35), Math.PI / 2));
    }

    /// <summary>内側の寸法に合わせて、四方の壁を作る。</summary>
    private static IEnumerable<Obstacle> Walls(double half, double south, double north) =>
        new[]
        {
            new Box(new Point(0, north + (WallThickness / 2)), WallThickness, 2 * half, 0),
            new Box(new Point(0, south - (WallThickness / 2)), WallThickness, 2 * half, 0),
            new Box(new Point(-half - (WallThickness / 2), (north + south) / 2), north - south, WallThickness, 0),
            new Box(new Point(half + (WallThickness / 2), (north + south) / 2), north - south, WallThickness, 0),
        }.Select(box => new Obstacle(ObstacleKind.Wall, box));
}
