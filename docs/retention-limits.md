# Retained strings and reusable collections (A4)

A3 limits the work performed on one JSON value. A4 separately limits data retained across calls. These limits do not make a partially populated target safe to publish after an error.

## String interner

`new SimpleStringInterner()` and `Shared.GlobalInterner` retain at most 16,384 distinct strings, 1,048,576 UTF-16 code units in aggregate, and 4096 UTF-16 code units per string. These are content budgets, not a byte-accurate managed heap limit: strings, dictionary nodes and synchronization also occupy memory. Temporary allocations and strings held by callers are outside the retained-cache counters.

Use `new SimpleStringInterner(maxEntries, maxRetainedChars, maxStringLength)` for explicit nonnegative budgets. Zero entries disable retention. Zero character budgets allow only empty strings. `MaxEntries`, `MaxRetainedChars` and `MaxStringLength` describe the configuration; `GetStatistics()` returns an internally consistent `EntryCount`/`RetainedChars` snapshot.

Hits use the concurrent dictionary's alternate span lookup without taking the insertion lock. After a miss, the interner allocates a string, takes the insertion lock, rechecks the lookup and budgets, then reserves budget before insertion. If insertion throws, it checks whether the dictionary published the key: a published entry keeps its reservation, while an unused reservation is returned before rethrowing. Concurrent additions cannot oversubscribe the limits. The interner has no eviction or background cleanup.

When a budget prevents retention, `Intern` returns the decoded value without adding it to the cache. Existing hits continue returning their canonical instance. Repeated new values after saturation therefore allocate repeatedly. This is a deliberate memory/CPU tradeoff; saturation does not reject otherwise valid JSON. JSON token budgets still apply independently before decoding.

Prefer an instance owned by a session or handler when values have that lifetime. Cache its `Intern` delegate once and release both instance and delegate when their owner ends. The global cache has process lifetime and finite budgets. An arbitrary `StringInternerDelegate` controls its own retention policy; the built-in interner cannot bound another implementation.

## FastList capacity

The original `FastList<T>(capacity, factory)` signature remains available. Its growth ceiling is `Math.Max(capacity, 4096)`. A caller explicitly choosing a larger initial capacity authorizes that larger allocation. Use `FastList<T>(capacity, maxCapacity, allowGrowth, factory)` to choose another finite ceiling or prohibit growth. Capacity arguments must satisfy `0 <= capacity <= maxCapacity <= Array.MaxLength`; this runtime array bound is not a promise that an allocation will fit available memory.

`Capacity` is current allocated storage; `MaxCapacity` and `AllowGrowth` are read-only policy. Growth doubles capacity, starts at four for empty storage, and clamps the last step to `MaxCapacity`. Forbidden growth throws `InvalidOperationException` before allocating or materializing another parser item. Both root and member collection parsers also retain the A3 element-count check, including for ordinary `List<T>`.

Expansion prepares arrays and new class elements before publishing the replacement storage. An allocation or factory failure preserves the previous storage and `Count`; side effects inside a user factory cannot be undone. Growth allocates, while additions within prepared storage can remain allocation-free. The collection requires single-owner use or external synchronization.

## Clear, deep reset and snapshots

`Clear()` and `Reset(false)` only set `Count` to zero, preserving reusable objects and the highest previously used extent. `Reset(true)` visits that entire extent, including slots hidden by a preceding clear and shorter fill. It invokes `IFastResettable.Reset()` on participating elements, preserves class instances, and resets structures by reference in the array. Non-resettable elements, including strings, are not automatically erased. This operation is not secure buffer clearing.

If an element's reset throws, earlier elements may already have changed; the used extent and count remain available for retry. Reset implementations should be idempotent. Completing a deep reset clears the tracked extent and count.

`Populate` retains partial-update semantics: an absent property preserves its current value. For a full independent snapshot, the owner must reset all relevant fields and nested collections before population, or use a separately prepared object graph. An element's reset implementation must cover its nested state; there is no reflective graph reset. Do not publish a target left partially modified after a parsing error.

For example, a reused class can implement `IFastResettable` by resetting its identifier and optional fields. Before reading a new full list snapshot, call `list.Reset(deepReset: true)` and then populate it. Use `Clear()` alone only when preservation of omitted fields is intentional within the same entity lifecycle. Tests in `FastListResourceTests` cover both behaviors, including a change of identity with an omitted field.

See also [per-value JSON budgets](json-read-limits.md).
