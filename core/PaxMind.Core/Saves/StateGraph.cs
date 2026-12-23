using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace PaxMind.Core.Saves;

/// <summary>Thrown when a save cannot be opened: another version of the game or its data, or a damaged file.</summary>
public sealed class SaveException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// What a field of the state is written as. New fields need no code here: the graph is walked by
/// reflection, so nothing can be forgotten. What comes from the data files (definitions) and the
/// world itself is never written; a world built from the same data already has it.
/// </summary>
internal static class StateLayout
{
    private static readonly Dictionary<Type, FieldInfo[]> Cache = [];

    /// <summary>Data files, back references and helpers that live for one tick only.</summary>
    public static bool Skipped(Type t)
        => t == typeof(WorldState) || t.IsDefined(typeof(DerivedAttribute), false) || t.Name.EndsWith("Definition", StringComparison.Ordinal) || typeof(Delegate).IsAssignableFrom(t);

    /// <summary>Every instance field, in a fixed order, that belongs to the state.</summary>
    public static FieldInfo[] Fields(Type t)
    {
        lock (Cache)
        {
            if (Cache.TryGetValue(t, out var known)) return known;
            var all = new List<FieldInfo>();
            for (var x = t; x is not null && x != typeof(object) && x != typeof(ValueType); x = x.BaseType)
                all.AddRange(x.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly));
            return Cache[t] = [.. all.Where(f => !Skipped(f.FieldType)).OrderBy(f => f.DeclaringType!.Name, StringComparer.Ordinal).ThenBy(f => f.Name, StringComparer.Ordinal)];
        }
    }

    /// <summary>The type and its fields as text: a save made with other fields is refused rather than misread.</summary>
    public static string Describe(Type t) => t.Name + "(" + string.Join(",", Fields(t).Select(f => f.Name + ":" + Short(f.FieldType))) + ")";

    private static string Short(Type t)
        => t.IsArray ? Short(t.GetElementType()!) + "[]" : t.IsGenericType ? t.Name + "<" + string.Join(",", t.GetGenericArguments().Select(Short)) + ">" : t.Name;

    public static bool IsList(Type t, out Type element) => Generic(t, typeof(List<>), out element);

    /// <summary>A read-only list in a record; what stands behind it does not matter, so it comes back as an array.</summary>
    public static bool IsReadOnlyList(Type t, out Type element) => Generic(t, typeof(IReadOnlyList<>), out element);

    public static bool IsMap(Type t) => t.IsGenericType && t.GetGenericTypeDefinition() is var g && (g == typeof(Dictionary<,>) || g == typeof(SortedDictionary<,>));

    private static bool Generic(Type t, Type of, out Type element)
    {
        bool yes = t.IsGenericType && t.GetGenericTypeDefinition() == of;
        element = yes ? t.GetGenericArguments()[0] : typeof(object);
        return yes;
    }

    /// <summary>Numbers whose arrays are copied as they lie in memory.</summary>
    public static bool IsPlain(Type t) => t.IsPrimitive;
}

/// <summary>Writes the state. An object met twice is written once, so what was shared stays shared.</summary>
internal sealed class StateWriter(BinaryWriter w)
{
    private readonly Dictionary<object, int> _seen = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, int> _strings = [];
    private readonly HashSet<Type> _described = [];

    /// <summary>The fields of an object that a new world already has.</summary>
    public void Fill(object target)
    {
        Header(target.GetType());
        foreach (var f in StateLayout.Fields(target.GetType())) Write(f.GetValue(target), f.FieldType);
    }

    private void Header(Type t)
    {
        if (_described.Add(t)) w.Write(StateLayout.Describe(t));
    }

    public void Write(object? value, Type type)
    {
        if (Nullable.GetUnderlyingType(type) is { } inner)
        {
            w.Write(value is not null);
            if (value is not null) Write(value, inner);
            return;
        }
        if (type.IsEnum) { w.Write(Convert.ToInt64(value)); return; }
        if (type.IsPrimitive) { Plain(value!); return; }
        if (type.IsValueType)
        {
            Header(type);
            foreach (var f in StateLayout.Fields(type)) Write(f.GetValue(value), f.FieldType);
            return;
        }
        if (value is null) { w.Write7BitEncodedInt(0); return; }
        if (type == typeof(string))
        {
            var s = (string)value;
            if (_strings.TryGetValue(s, out int at)) { w.Write7BitEncodedInt(at + 2); return; }
            _strings[s] = _strings.Count;
            w.Write7BitEncodedInt(1);
            w.Write(s);
            return;
        }
        if (_seen.TryGetValue(value, out int id)) { w.Write7BitEncodedInt(id + 2); return; }
        _seen[value] = _seen.Count;
        w.Write7BitEncodedInt(1);
        Body(value, type);
    }

    private void Body(object value, Type type)
    {
        if (type.IsArray)
        {
            var array = (Array)value;
            Items(array, array.Length, type.GetElementType()!);
        }
        else if (StateLayout.IsList(type, out var item)) Items((IEnumerable)value, ((ICollection)value).Count, item);
        else if (StateLayout.IsReadOnlyList(type, out item))
        {
            var items = ((IEnumerable)value).Cast<object?>().ToList();
            Items(items, items.Count, item);
        }
        else if (StateLayout.IsMap(type))
        {
            var map = (IDictionary)value;
            var kv = type.GetGenericArguments();
            w.Write(map.Count);
            foreach (DictionaryEntry e in map)
            {
                Write(e.Key, kv[0]);
                Write(e.Value, kv[1]);
            }
        }
        else
        {
            Own(value.GetType(), type);
            Header(type);
            foreach (var f in StateLayout.Fields(type)) Write(f.GetValue(value), f.FieldType);
        }
    }

    private void Items(IEnumerable items, int count, Type item)
    {
        w.Write(count);
        if (items is Array array && StateLayout.IsPlain(item))
        {
            w.Write(MemoryMarshal.CreateReadOnlySpan(ref MemoryMarshal.GetArrayDataReference(array), Buffer.ByteLength(array)));
            return;
        }
        foreach (var x in items) Write(x, item);
    }

    /// <summary>Only the game's own classes, and exactly the type the field names: anything else would come back wrong.</summary>
    internal static void Own(Type actual, Type declared)
    {
        if (actual != declared || declared.Assembly != typeof(WorldState).Assembly)
            throw new NotSupportedException($"the state holds a {actual} in a field of type {declared}; saves do not know how to write it");
    }

    private void Plain(object v)
    {
        switch (v)
        {
            case bool x: w.Write(x); break;
            case byte x: w.Write(x); break;
            case int x: w.Write(x); break;
            case long x: w.Write(x); break;
            case ulong x: w.Write(x); break;
            case float x: w.Write(x); break;
            case double x: w.Write(x); break;
            default: throw new NotSupportedException($"the state holds a {v.GetType()}; saves do not know how to write it");
        }
    }
}

/// <summary>Reads what <see cref="StateWriter"/> wrote into a world freshly built from the same data.</summary>
internal sealed class StateReader(BinaryReader r)
{
    private readonly List<object> _seen = [];
    private readonly List<string> _strings = [];
    private readonly HashSet<Type> _described = [];

    /// <summary>Fills a table; arrays must be as long as the data makes them.</summary>
    public void Fill(object target)
    {
        Header(target.GetType());
        foreach (var f in StateLayout.Fields(target.GetType()))
        {
            var fresh = f.GetValue(target);
            var read = Read(f.FieldType);
            if (fresh is Array a && read is Array b && a.Length != b.Length)
                throw new SaveException($"{target.GetType().Name}.{f.Name}: {b.Length} in the save, {a.Length} in the game");
            f.SetValue(target, read);
        }
    }

    private void Header(Type t)
    {
        if (!_described.Add(t)) return;
        string saved = r.ReadString();
        if (saved != StateLayout.Describe(t)) throw new SaveException($"the save holds {saved}, the game {StateLayout.Describe(t)}");
    }

    public object? Read(Type type)
    {
        if (Nullable.GetUnderlyingType(type) is { } inner) return r.ReadBoolean() ? Read(inner) : null;
        if (type.IsEnum) return Enum.ToObject(type, r.ReadInt64());
        if (type.IsPrimitive) return Plain(type);
        if (type.IsValueType)
        {
            Header(type);
            object box = RuntimeHelpers.GetUninitializedObject(type);
            foreach (var f in StateLayout.Fields(type)) f.SetValue(box, Read(f.FieldType));
            return box;
        }
        int tag = r.Read7BitEncodedInt();
        if (tag == 0) return null;
        if (type == typeof(string))
        {
            if (tag > 1) return _strings[tag - 2];
            string s = r.ReadString();
            _strings.Add(s);
            return s;
        }
        return tag > 1 ? _seen[tag - 2] : Body(type);
    }

    private object Body(Type type)
    {
        int slot = _seen.Count;
        _seen.Add(null!); // what is inside comes after it
        if (type.IsArray) return _seen[slot] = Items(type.GetElementType()!);
        if (StateLayout.IsReadOnlyList(type, out var item)) return _seen[slot] = Items(item);
        if (StateLayout.IsList(type, out item))
        {
            var items = Items(item);
            var list = (IList)Activator.CreateInstance(type)!;
            foreach (var x in items) list.Add(x);
            return _seen[slot] = list;
        }
        if (StateLayout.IsMap(type))
        {
            var map = (IDictionary)Activator.CreateInstance(type)!;
            var kv = type.GetGenericArguments();
            for (int n = Count(); n > 0; n--)
            {
                var key = Read(kv[0])!;
                map.Add(key, Read(kv[1]));
            }
            return _seen[slot] = map;
        }
        StateWriter.Own(type, type);
        Header(type);
        object made = RuntimeHelpers.GetUninitializedObject(type);
        _seen[slot] = made;
        foreach (var f in StateLayout.Fields(type)) f.SetValue(made, Read(f.FieldType));
        return made;
    }

    private Array Items(Type item)
    {
        int n = Count();
        var array = Array.CreateInstance(item, n);
        if (StateLayout.IsPlain(item))
        {
            // lists of numbers are written one by one, but the bytes are the same
            r.BaseStream.ReadExactly(MemoryMarshal.CreateSpan(ref MemoryMarshal.GetArrayDataReference(array), Buffer.ByteLength(array)));
            return array;
        }
        for (int i = 0; i < n; i++) array.SetValue(Read(item), i);
        return array;
    }

    private int Count()
    {
        int n = r.ReadInt32();
        if (n < 0 || n > r.BaseStream.Length - r.BaseStream.Position && n > 0 && r.BaseStream.CanSeek) throw new SaveException("damaged save");
        return n;
    }

    private object Plain(Type t)
        => t == typeof(bool) ? (object)r.ReadBoolean() : t == typeof(byte) ? (object)r.ReadByte() : t == typeof(int) ? (object)r.ReadInt32() : t == typeof(long) ? (object)r.ReadInt64()
            : t == typeof(ulong) ? (object)r.ReadUInt64() : t == typeof(float) ? (object)r.ReadSingle() : t == typeof(double) ? (object)r.ReadDouble()
            : throw new NotSupportedException($"saves do not know how to read a {t}");
}

/// <summary>On a class that holds only what can be worked out again from the state: saves leave it out.</summary>
[AttributeUsage(AttributeTargets.Class)]
internal sealed class DerivedAttribute : Attribute;
