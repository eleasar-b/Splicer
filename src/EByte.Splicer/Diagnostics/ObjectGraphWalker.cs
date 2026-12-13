using System.Reflection;
using System.Runtime.Loader;
using System.Text;

namespace EByte.Splicer.Diagnostics;

/// <summary>
/// Searches the object graph breadth-first, through all instance fields and array elements, for
/// objects, delegates and types of one unloaded load context. Weak references are not followed
/// because they are stored as handles, not as object references. One walker is used for one
/// search and dropped afterwards, together with everything it visited.
/// </summary>
/// <param name="assemblyLoadContext">The load context that should have been collected.</param>
/// <param name="maxObjects">The maximum number of objects to visit.</param>
/// <param name="internals">
/// Splicer's own objects. They are reachable from every plug-in's container, so they are skipped
/// except under a root of kind <see cref="LeakKind.Splicer"/>; otherwise a reference from one plug-in
/// would be attributed to whichever plug-in is searched first.
/// </param>
internal sealed class ObjectGraphWalker(AssemblyLoadContext assemblyLoadContext, int maxObjects, IReadOnlyList<object> internals)
{
    private const BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
    private const BindingFlags AnyEvent = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    private readonly HashSet<object> _visited = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Type, bool> _belongs = [];
    private readonly Dictionary<Type, FieldInfo[]> _fields = [];
    private int _enqueued;
    private bool _skipInternals;

    /// <summary>Gets a value indicating whether the search stopped because it visited too many objects.</summary>
    public bool BudgetExceeded { get; private set; }

    /// <summary>Searches everything reachable from a root that was not reached from an earlier root.</summary>
    /// <param name="graphRoot">The root.</param>
    /// <returns>The chains that end in the unloaded load context.</returns>
    public List<GraphHit> Walk(GraphRoot graphRoot)
    {
        _skipInternals = graphRoot.Kind != LeakKind.Splicer;
        var hits = new List<GraphHit>();
        var nodes = new List<GraphNode>();
        var queue = new Queue<int>();
        Enqueue(nodes, queue, new GraphNode(graphRoot.Value!, -1, "", graphRoot.HolderType, graphRoot.FieldName), graphRoot.Value);

        while (queue.TryDequeue(out var index))
        {
            if (_enqueued > maxObjects)
            {
                BudgetExceeded = true;
                break;
            }

            var value = nodes[index].Value;
            if (value is Delegate handlers)
            {
                VisitDelegate(handlers, index, graphRoot, nodes, queue, hits);
            }
            else if (IsTarget(value))
            {
                hits.Add(Hit(graphRoot, nodes, index, Describe(value), eventName: null));
            }
            else if (value is Array array)
            {
                VisitArray(array, index, nodes, queue);
            }
            else if (!IsLeaf(value))
            {
                VisitFields(value, index, nodes, queue);
            }
        }

        return hits;
    }

    private void VisitDelegate(Delegate handlers, int index, GraphRoot graphRoot, List<GraphNode> nodes, Queue<int> queue, List<GraphHit> hits)
    {
        foreach (var handler in handlers.GetInvocationList())
        {
            var methodInfo = handler.Method;
            if (BelongsTo(methodInfo.DeclaringType) || (handler.Target is { } owner && IsTarget(owner)))
            {
                var graphNode = nodes[index];
                var eventName = FindEvent(graphNode.HolderType, graphNode.FieldName, handlers.GetType()) is { } eventInfo
                    ? $"{eventInfo.DeclaringType?.FullName}.{eventInfo.Name}"
                    : null;
                hits.Add(Hit(graphRoot, nodes, index, $"{methodInfo.DeclaringType?.FullName}.{methodInfo.Name}", eventName));
            }
            else if (handler.Target is { } other)
            {
                Enqueue(nodes, queue, new GraphNode(other, index, $" -> {methodInfo.Name}.Target", null, null), other);
            }
        }
    }

    /// <summary>
    /// Finds the event a delegate field belongs to: a field-like event has the field's name; an event
    /// with custom accessors is matched by its handler type if that is unambiguous.
    /// </summary>
    private static EventInfo? FindEvent(Type? holderType, string? fieldName, Type handlerType)
    {
        if (holderType is null || fieldName is null)
        {
            return null;
        }

        if (holderType.GetEvent(fieldName, AnyEvent) is { } namedEventInfo)
        {
            return namedEventInfo;
        }

        var candidates = holderType.GetEvents(AnyEvent).Where(e => e.EventHandlerType == handlerType).Take(2).ToList();
        return candidates.Count == 1 ? candidates[0] : null;
    }

    private void VisitArray(Array array, int index, List<GraphNode> nodes, Queue<int> queue)
    {
        if (array.GetType().GetElementType() is not { } elementType || IsScalar(elementType))
        {
            return;
        }

        var i = 0;
        foreach (var item in array)
        {
            Enqueue(nodes, queue, new GraphNode(item!, index, $"[{i++}]", null, null), item);
        }
    }

    private void VisitFields(object value, int index, List<GraphNode> nodes, Queue<int> queue)
    {
        var type = value.GetType();
        foreach (var fieldInfo in Fields(type))
        {
            object? child;
            try
            {
                child = fieldInfo.GetValue(value);
            }
            catch (Exception ex) when (ex is NotSupportedException or FieldAccessException or ArgumentException or TargetInvocationException)
            {
                continue;
            }

            Enqueue(nodes, queue, new GraphNode(child!, index, "." + fieldInfo.Name, fieldInfo.DeclaringType, fieldInfo.Name), child);
        }
    }

    private void Enqueue(List<GraphNode> nodes, Queue<int> queue, GraphNode graphNode, object? value)
    {
        if (value is null || TryGetType(value) is not { } type || IsScalar(type)
            || (_skipInternals && internals.Contains(value, ReferenceEqualityComparer.Instance)))
        {
            return;
        }

        // Boxed value types are fresh copies every time; only reference types can form cycles.
        // A struct that only holds scalars cannot lead anywhere, unless it is a plug-in type itself.
        if (type.IsValueType ? Fields(type).Length == 0 && !BelongsTo(type) : !_visited.Add(value))
        {
            return;
        }

        _enqueued++;
        nodes.Add(graphNode);
        queue.Enqueue(nodes.Count - 1);
    }

    /// <summary>
    /// Gets the type of an object found in the heap graph, or null for runtime-internal objects
    /// without one: since .NET 11, runtime-async continuations throw from <see cref="object.GetType"/>.
    /// </summary>
    private static Type? TryGetType(object value)
    {
        try
        {
            return value.GetType();
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    private FieldInfo[] Fields(Type type)
    {
        if (!_fields.TryGetValue(type, out var fields))
        {
            var all = new List<FieldInfo>();
            for (var t = type; t is not null; t = t.BaseType)
            {
                all.AddRange(t.GetFields(InstanceFields).Where(f => !IsScalar(f.FieldType)));
            }

            _fields[type] = fields = [.. all];
        }

        return fields;
    }

    private static bool IsScalar(Type type)
    {
        return type.IsPrimitive || type.IsEnum || type.IsPointer || type.IsFunctionPointer || type.IsByRef || type == typeof(string) || type == typeof(decimal);
    }

    private static bool IsLeaf(object value)
    {
        return value is MemberInfo or Assembly or Module or Pointer or WeakReference;
    }

    private bool IsTarget(object value)
    {
        return value switch
        {
            AssemblyLoadContext context => ReferenceEquals(context, assemblyLoadContext),
            Type type => BelongsTo(type),
            MemberInfo memberInfo => BelongsTo(memberInfo.DeclaringType),
            Assembly assembly => ReferenceEquals(AssemblyLoadContext.GetLoadContext(assembly), assemblyLoadContext),
            Module module => ReferenceEquals(AssemblyLoadContext.GetLoadContext(module.Assembly), assemblyLoadContext),
            _ => BelongsTo(value.GetType()),
        };
    }

    private bool BelongsTo(Type? type)
    {
        if (type is null)
        {
            return false;
        }

        if (!_belongs.TryGetValue(type, out var belongs))
        {
            belongs = ReferenceEquals(AssemblyLoadContext.GetLoadContext(type.Assembly), assemblyLoadContext)
                      || (type.HasElementType && BelongsTo(type.GetElementType()))
                      || (type.IsConstructedGenericType && type.GetGenericArguments().Any(BelongsTo));
            _belongs[type] = belongs;
        }

        return belongs;
    }

    private static string Describe(object value)
    {
        return value switch
        {
            AssemblyLoadContext context => $"its load context '{context.Name}'",
            Type type => $"its type {type.FullName}",
            MemberInfo memberInfo => $"its member {memberInfo.DeclaringType?.FullName}.{memberInfo.Name}",
            Assembly assembly => $"its assembly {assembly.GetName().Name}",
            _ => $"an instance of {value.GetType().FullName}",
        };
    }

    private static GraphHit Hit(GraphRoot graphRoot, List<GraphNode> nodes, int index, string target, string? eventName)
    {
        var edges = new List<string>();
        var viaTimer = false;
        for (var i = index; i >= 0; i = nodes[i].Parent)
        {
            edges.Add(nodes[i].Edge);
            viaTimer |= nodes[i].Value.GetType().FullName == "System.Threading.TimerQueueTimer";
        }

        edges.Reverse();
        var path = new StringBuilder(graphRoot.Description).AppendJoin("", edges).Append(" -> ").Append(target).ToString();
        return new GraphHit(graphRoot.Description, graphRoot.Kind, graphRoot.PluginKey, path, target, eventName, viaTimer);
    }
}
