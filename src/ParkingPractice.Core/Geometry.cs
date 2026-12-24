namespace ParkingPractice.Core;

/// <summary>真上から見た地面の位置(メートル)。Xは東、Yは北を正とする。</summary>
public readonly record struct Point(double X, double Y)
{
    /// <summary>2つの位置を足す。</summary>
    public static Point operator +(Point a, Point b) => new(a.X + b.X, a.Y + b.Y);

    /// <summary>位置の差を求める。</summary>
    public static Point operator -(Point a, Point b) => new(a.X - b.X, a.Y - b.Y);

    /// <summary>長さを変える。</summary>
    public static Point operator *(Point a, double scale) => new(a.X * scale, a.Y * scale);

    /// <summary>内積。</summary>
    public double Dot(Point other) => (X * other.X) + (Y * other.Y);

    /// <summary>向き(北を0とした時計回りのラジアン)の単位ベクトル。</summary>
    public static Point Direction(double heading) => new(Math.Sin(heading), Math.Cos(heading));
}

/// <summary>向きのある長方形。車、枠、壁を表す。</summary>
/// <param name="Center">中心。</param>
/// <param name="Length">向きに沿った長さ。</param>
/// <param name="Width">幅。</param>
/// <param name="Heading">向き(北を0とした時計回りのラジアン)。</param>
public readonly record struct Box(Point Center, double Length, double Width, double Heading)
{
    /// <summary>前方向。</summary>
    public Point Forward => Point.Direction(Heading);

    /// <summary>右方向。</summary>
    public Point Right => Point.Direction(Heading + (Math.PI / 2));

    /// <summary>4つの角。</summary>
    public IReadOnlyList<Point> Corners
    {
        get
        {
            var forward = Forward * (Length / 2);
            var right = Right * (Width / 2);
            return [Center + forward + right, Center + forward - right, Center - forward - right, Center - forward + right];
        }
    }

    /// <summary>周囲を一定の幅だけ広げる。</summary>
    public Box Expand(double margin) => this with { Length = Length + (2 * margin), Width = Width + (2 * margin) };

    /// <summary>別の長方形と重なっているか。辺が触れるだけなら重なりとしない。</summary>
    public bool Intersects(Box other)
    {
        // どちらかの長方形の辺の向きから見て隙間があれば、重なっていない(分離軸の定理)。
        foreach (var axis in (Point[])[Forward, Right, other.Forward, other.Right])
        {
            var distance = Math.Abs((other.Center - Center).Dot(axis));
            if (distance >= Radius(axis) + other.Radius(axis) - 1e-9)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>別の長方形がすっかり内側に収まっているか。</summary>
    public bool Contains(Box other)
    {
        foreach (var corner in other.Corners)
        {
            var offset = corner - Center;
            if (Math.Abs(offset.Dot(Forward)) > Length / 2 || Math.Abs(offset.Dot(Right)) > Width / 2)
            {
                return false;
            }
        }

        return true;
    }

    private double Radius(Point axis) =>
        (Math.Abs(Forward.Dot(axis)) * Length / 2) + (Math.Abs(Right.Dot(axis)) * Width / 2);
}
