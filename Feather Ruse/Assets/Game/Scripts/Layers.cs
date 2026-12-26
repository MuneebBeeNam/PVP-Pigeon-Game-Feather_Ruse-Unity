/// <summary>Physics layers. The project builder names them in the project settings.</summary>
public static class Layers
{
    public const int Bird = 6;
    /// <summary>Railings: birds can't walk through them, but shots pass between the bars.</summary>
    public const int Fence = 7;

    /// <summary>Roofs, walls and equipment.</summary>
    public const int Solid = 1 << 0;
}
