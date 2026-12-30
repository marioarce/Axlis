namespace Axlis.ORM.Core;

/// <summary>
/// A value that is read when it is needed, and kept. <c>null</c> is a value too. Several threads may each read
/// it, and all of them get the value that is kept. Keep it in a field that is not <c>readonly</c>.
/// </summary>
/// <typeparam name="T">The type of the value.</typeparam>
internal struct ReadOnce<T>
{
    // One object for the value, so that "read, and null" is not the same as "not read".
    private Box? _box;

    /// <summary>Gets the value if it is known. Reads nothing.</summary>
    public T? Current => Volatile.Read(ref _box) is { } box ? box.Value : default;

    /// <summary>Gets the kept value, or reads and keeps it.</summary>
    /// <param name="read">Reads the value. When it throws, nothing is kept, and the next call reads again.</param>
    public T Get(Func<T> read)
    {
        var box = Volatile.Read(ref _box);
        if (box == null)
        {
            var created = new Box(read());
            box = Interlocked.CompareExchange(ref _box, created, null) ?? created;
        }

        return box.Value;
    }

    /// <summary>Sets the value. It replaces one that was read, and is never replaced by reading.</summary>
    public void Set(T value) => Volatile.Write(ref _box, new Box(value));

    private sealed class Box(T value)
    {
        public T Value { get; } = value;
    }
}
