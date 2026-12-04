#pragma warning disable MA0048
#pragma warning disable MA0012

using System.Collections;
using System.Runtime.CompilerServices;
using System.Reflection;

namespace GapSonar.Core.Shared.Infrastructure.Collections;

/// <summary>
/// Interface for objects that need to be reset when returned to the pool (FastList).
/// </summary>
public interface IFastResettable
{
    void Reset();
}

/// <summary>
/// A high-performance, zero-allocation list with pre-allocated storage.
/// Designed for HFT scenarios where garbage collection overhead must be avoided.
/// </summary>
/// <typeparam name="T">The type of elements in the list.</typeparam>
public sealed class FastList<T> : IList<T>, IReadOnlyList<T>
{
    private T[] _items;
    private T[]? _initialRefs; // Tracking for integrity checks
    private const int DefaultMaxCapacity = 4096;
    private int _count;
    private int _usedExtent;
    private readonly Func<T>? _factory;
    private delegate void ResetItem(ref T item);
    private static readonly ResetItem? ItemResetter = CreateItemResetter();

    /// <summary>
    /// Gets the currently allocated capacity of the list.
    /// </summary>
    public int Capacity => _items.Length;

    /// <summary>Maximum allocated capacity permitted by this list's owner.</summary>
    public int MaxCapacity { get; }

    /// <summary>Whether additions may allocate beyond the initially prepared capacity.</summary>
    public bool AllowGrowth { get; }

    public int Count => _count;

    public bool IsReadOnly => false;

    /// <summary>
    /// Initializes a new instance of the <see cref="FastList{T}"/> class.
    /// </summary>
    /// <param name="capacity">Initial allocated capacity.</param>
    /// <param name="factory">Optional factory for pre-populated class elements.</param>
    public FastList(int capacity, Func<T>? factory = null)
        : this(capacity, Math.Max(capacity, DefaultMaxCapacity), allowGrowth: true, factory)
    {
    }

    /// <summary>Creates storage with an explicit finite limit and optional growth.</summary>
    /// <param name="capacity">Initial capacity, between zero and maxCapacity.</param>
    /// <param name="maxCapacity">Maximum capacity, between zero and Array.MaxLength.</param>
    /// <param name="allowGrowth">False prohibits allocations after construction.</param>
    /// <param name="factory">Optional factory for class elements, invoked before publishing growth.</param>
    public FastList(int capacity, int maxCapacity, bool allowGrowth, Func<T>? factory = null)
    {
        if (maxCapacity < 0 || maxCapacity > Array.MaxLength) throw new ArgumentOutOfRangeException(nameof(maxCapacity));
        if (capacity < 0 || capacity > maxCapacity) throw new ArgumentOutOfRangeException(nameof(capacity));
        MaxCapacity = maxCapacity;
        AllowGrowth = allowGrowth;
        _factory = factory;
        _items = new T[capacity];
        if (!typeof(T).IsValueType && typeof(T) != typeof(string)) _initialRefs = new T[capacity];
        if (!typeof(T).IsValueType) Preallocate(_items, _initialRefs, 0, capacity);
    }

    private void Preallocate(T[] items, T[]? initialRefs, int start, int end)
    {
        bool isString = typeof(T) == typeof(string);
        for (int i = start; i < end; i++)
        {
            T item = isString
                ? (T)(object)string.Empty
                : (_factory is not null ? _factory() : Activator.CreateInstance<T>()!);
            items[i] = item;
            if (initialRefs is not null) initialRefs[i] = item;
        }
    }

    /// <summary>
    /// Verifies that no object references have been replaced in the list storage.
    /// Only applicable for class types (excluding strings).
    /// </summary>
    public void VerifyIntegrity()
    {
        if (_initialRefs is null) return;

        for (int i = 0; i < _items.Length; i++)
        {
            if (!ReferenceEquals(_items[i], _initialRefs[i]))
            {
                throw new InvalidOperationException($"FastList integrity violation: object at index {i} was replaced! This indicates an accidental allocation or assignment.");
            }
        }
    }

    /// <summary>
    /// Gets or sets the element at the specified index.
    /// </summary>
    public T this[int index]
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            if ((uint)index >= (uint)_count) ThrowIndexOutOfRange();
            return _items[index];
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        set
        {
            if ((uint)index >= (uint)_count) ThrowIndexOutOfRange();
            _items[index] = value;
        }
    }

    /// <summary>
    /// Returns a reference to the item at the specified index.
    /// Use this for high-performance mutation of structs or avoiding copy overhead.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref T GetRef(int index)
    {
        if ((uint)index >= (uint)_count) ThrowIndexOutOfRange();
        return ref _items[index];
    }

    /// <summary>
    /// Advances the count and returns a reference to the next slot in the pre-allocated array.
    /// This is the primary method for zero-allocation parsing.
    /// Growth allocates only when permitted by AllowGrowth and MaxCapacity.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref T AddAndGetRef()
    {
        int index = _count;
        if ((uint)index >= (uint)_items.Length)
        {
            Expand();
        }
        _count = index + 1;
        if (_count > _usedExtent) _usedExtent = _count;
        return ref _items[index];
    }

    /// <summary>
    /// Adds an item to the list. For reference types, consider using AddAndGetRef() to avoid creating new instances externally.
    /// Growth allocates only when permitted by AllowGrowth and MaxCapacity.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Add(T item)
    {
        int index = _count;
        if ((uint)index >= (uint)_items.Length)
        {
            Expand();
        }
        _items[index] = item;
        _count = index + 1;
        if (_count > _usedExtent) _usedExtent = _count;
    }

    /// <summary>Rejects forbidden growth before the parser materializes the next element.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void CheckCanAppend()
    {
        if (_count == _items.Length) GetGrowthCapacity();
    }

    private int GetGrowthCapacity()
    {
        int capacity = _items.Length;
        if (!AllowGrowth || capacity >= MaxCapacity) ThrowCapacityExceeded();
        return (int)Math.Min(capacity == 0 ? 4L : (long)capacity * 2, MaxCapacity);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Expand()
    {
        int oldCapacity = _items.Length;
        int newCapacity = GetGrowthCapacity();
        T[] newItems = new T[newCapacity];
        Array.Copy(_items, newItems, oldCapacity);
        T[]? newInitialRefs = null;
        if (_initialRefs is not null)
        {
            newInitialRefs = new T[newCapacity];
            Array.Copy(_initialRefs, newInitialRefs, oldCapacity);
        }
        if (!typeof(T).IsValueType) Preallocate(newItems, newInitialRefs, oldCapacity, newCapacity);

        // All allocation and user factory calls have succeeded. Publish the new storage together.
        _items = newItems;
        _initialRefs = newInitialRefs;
    }

    /// <summary>
    /// Clears the list by setting Count to 0. Does not release references to objects.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Clear()
    {
        // For HFT, we often don't want to clear the array references (Array.Clear),
        // because we want to reuse those objects in the next cycle.
        // We just reset the count.
        _count = 0;
    }

    /// <summary>
    /// Clears Count and optionally resets every slot used since the previous successful deep reset.
    /// IFastResettable class instances are preserved; structures are reset by reference in storage.
    /// A failed item reset leaves Count and the used range available for a retry.
    /// </summary>
    public void Reset(bool deepReset = false)
    {
        if (deepReset)
        {
            if (ItemResetter is not null)
            {
                for (int i = 0; i < _usedExtent; i++) ItemResetter(ref _items[i]);
            }
            _usedExtent = 0;
        }
        _count = 0;
    }

    private static ResetItem? CreateItemResetter()
    {
        if (!typeof(IFastResettable).IsAssignableFrom(typeof(T))) return null;
        return typeof(FastList<T>).GetMethod(nameof(ResetConstrained), BindingFlags.Static | BindingFlags.NonPublic)!
            .MakeGenericMethod(typeof(T)).CreateDelegate<ResetItem>();
    }

    private static void ResetConstrained<TItem>(ref TItem item) where TItem : IFastResettable
    {
        if (item is not null) item.Reset();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Contains(T item)
    {
        return IndexOf(item) != -1;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void CopyTo(T[] array, int arrayIndex)
    {
        Array.Copy(_items, 0, array, arrayIndex, _count);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int IndexOf(T item)
    {
        return Array.IndexOf(_items, item, 0, _count);
    }

    public void Insert(int index, T item) => throw new NotSupportedException("Insert is not supported in FastList to maintain order/performance.");

    public bool Remove(T item) => throw new NotSupportedException("Remove is not supported in FastList.");

    public void RemoveAt(int index) => throw new NotSupportedException("RemoveAt is not supported in FastList.");

    public IEnumerator<T> GetEnumerator()
    {
        for (int i = 0; i < _count; i++)
        {
            yield return _items[i];
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    private static void ThrowIndexOutOfRange() => throw new IndexOutOfRangeException();
    private static void ThrowCapacityExceeded() => throw new InvalidOperationException("FastList capacity exceeded.");
}
