// ============================================================================
// SitefinityCommunity.Mcp - Sitefinity Plugin
// Drop this file into your Sitefinity web app project.
//
// Deliberately has NO Sitefinity or ServiceStack references: the MCP test
// project links this file directly so the override walk is unit-tested without
// a Sitefinity runtime. Sitefinity's config model is read by reflection, using
// member names verified against the decompiled 15.4 assemblies.
// ============================================================================

#if NET
// Only the MCP test project (nullable enabled) defines NET; .NET Framework builds skip this block.
#nullable disable
#endif

using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;

namespace SitefinityCommunity.Mcp.SitefinityPlugin
{
    /// <summary>
    /// Finds the config values someone actually set, using Sitefinity's own change tracking rather than a
    /// comparison against defaults.
    /// <para>
    /// How Sitefinity 15.4 records an override (from the decompiled <c>Telerik.Sitefinity.Configuration</c>):
    /// every <c>ConfigElement</c> keeps a private <c>Dictionary&lt;ConfigProperty, object&gt; values</c>. When
    /// <c>XmlConfigProvider</c> loads a persisted value from a config file or the database, it stores it via
    /// <c>SetPersistedRawValue</c> as an internal <c>PersistedValueWrapper</c> whose <c>Source</c> is
    /// <c>FileSystem</c>, <c>Database</c> or <c>Import</c>. A value that was never persisted is either absent
    /// from the dictionary (resolved from <c>ConfigProperty.DefaultValue</c> on read) or stored unwrapped by
    /// code that builds the defaults. The same wrapper source decides what <c>XmlConfigProvider</c> writes
    /// back on save, so it is the platform's own definition of "overridden".
    /// </para>
    /// <para>
    /// Do not use <c>ConfigElement.Source</c> for this. A nested element's own source is <c>NotSet</c>, and
    /// the getter then returns the parent's. A <c>ConfigSection</c> sets its source to <c>Default</c> in its
    /// constructor, so every nested element reports <c>Default</c> even when its leaves were overridden.
    /// Pruning on it dropped real overrides such as <c>MobileApp.Enabled</c>.
    /// </para>
    /// <para>
    /// The walk covers only what is stored, so subtrees nobody touched are never materialized. Lazy
    /// collection items (<c>ConfigElementLazyItem</c>) whose recorded sources are all <c>Default</c> were
    /// never touched by persisted config and are skipped without being loaded. That is what keeps a huge
    /// section like <c>ContentViewConfig</c> cheap.
    /// </para>
    /// </summary>
    public static class McpConfigOverrides
    {
        private const string ConfigElementTypeName = "ConfigElement";
        private const string ConfigElementCollectionTypeName = "ConfigElementCollection";
        private const string PersistedValueWrapperTypeName = "PersistedValueWrapper";
        private const string EnvironmentValueTypeName = "EnvironmentValue";

        private const BindingFlags InstanceAny = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private static readonly ConcurrentDictionary<Type, FieldInfo> ValuesFields = new ConcurrentDictionary<Type, FieldInfo>();

        /// <summary>
        /// Receives one overridden leaf: the element that owns it, the config property name, and the
        /// dotted path of the leaf from the section root.
        /// </summary>
        public delegate void OverrideVisitor(object owner, string propertyName, string path);

        /// <summary>
        /// True when this Sitefinity version exposes the per-value tracking the walk depends on. When it
        /// returns false the caller must fall back to comparing values against declared defaults.
        /// </summary>
        public static bool CanTrack(object element)
        {
            return element != null && GetValuesField(element.GetType()) != null;
        }

        /// <summary>
        /// Walks <paramref name="root"/> and reports every overridden leaf at any depth, including inside
        /// nested elements and collection items. <paramref name="onDefaultSkipped"/> is called once per
        /// stored leaf (or untouched lazy item) that holds no override.
        /// </summary>
        public static void Walk(object root, int maxDepth, OverrideVisitor onOverride, Action onDefaultSkipped)
        {
            if (root == null || onOverride == null)
            {
                return;
            }

            var visited = new HashSet<object>(ReferenceComparer.Instance);
            WalkElement(root, string.Empty, 0, maxDepth, onOverride, onDefaultSkipped ?? (() => { }), visited);
        }

        /// <summary>
        /// True when a stored raw value is an override: a <c>PersistedValueWrapper</c> loaded from a file,
        /// the database or an import (and not marked to be restored to its default), or one that carries
        /// an environment-variable value.
        /// </summary>
        public static bool IsOverride(object storedValue)
        {
            if (storedValue == null || storedValue.GetType().Name != PersistedValueWrapperTypeName)
            {
                return false;
            }

            if (ReadBool(storedValue, "RestoreToDefault"))
            {
                return false;
            }

            var source = ReadMember(storedValue, "Source");
            var sourceName = source == null ? string.Empty : source.ToString();

            if (sourceName == "FileSystem" || sourceName == "Database" || sourceName == "Import")
            {
                return true;
            }

            var inner = ReadMember(storedValue, "Value");
            return inner != null && inner.GetType().Name == EnvironmentValueTypeName;
        }

        private static void WalkElement(
            object element, string path, int depth, int maxDepth, OverrideVisitor onOverride, Action onDefaultSkipped,
            HashSet<object> visited)
        {
            if (element == null || depth > maxDepth || !visited.Add(element))
            {
                return;
            }

            foreach (var entry in SnapshotStoredValues(element))
            {
                var name = ReadMember(entry.Key, "Name") as string;

                if (string.IsNullOrEmpty(name))
                {
                    continue;
                }

                var childPath = string.IsNullOrEmpty(path) ? name : path + "." + name;
                var raw = entry.Value;
                var value = Unwrap(raw);

                if (value != null && IsConfigElement(value.GetType()))
                {
                    if (IsConfigElementCollection(value.GetType()))
                    {
                        WalkCollection(value, childPath, depth + 1, maxDepth, onOverride, onDefaultSkipped, visited);
                    }
                    else
                    {
                        WalkElement(value, childPath, depth + 1, maxDepth, onOverride, onDefaultSkipped, visited);
                    }

                    continue;
                }

                if (IsOverride(raw))
                {
                    onOverride(element, name, childPath);
                }
                else
                {
                    onDefaultSkipped();
                }
            }
        }

        private static void WalkCollection(
            object collection, string path, int depth, int maxDepth, OverrideVisitor onOverride, Action onDefaultSkipped,
            HashSet<object> visited)
        {
            if (depth > maxDepth || visited.Contains(collection))
            {
                return;
            }

            // A collection is itself an element; report any leaves it stores directly, then its items.
            WalkElement(collection, path, depth, maxDepth, onOverride, onDefaultSkipped, visited);

            var items = ReadMember(collection, "Items") as IEnumerable;
            if (items == null)
            {
                return;
            }

            var index = 0;
            foreach (var item in Snapshot(items))
            {
                var currentIndex = index;
                index++;

                if (item == null || ReadBool(item, "IsDeleted"))
                {
                    continue;
                }

                if (ReadBool(item, "IsLazy") && !WasTouchedByPersistedConfig(item))
                {
                    onDefaultSkipped();
                    continue;
                }

                object child;
                try
                {
                    child = ReadMember(item, "Element");
                }
                catch (Exception)
                {
                    continue;
                }

                if (child == null)
                {
                    continue;
                }

                var key = ElementKey(child) ?? (ReadMember(item, "Key") as string) ?? currentIndex.ToString();
                WalkElement(child, path + "[" + key + "]", depth + 1, maxDepth, onOverride, onDefaultSkipped, visited);
            }
        }

        /// <summary>
        /// A lazy item records every config source that contributed to it: the private <c>sources</c> list
        /// once <c>AddSource</c> has run, otherwise the single <c>ItemProperties["configSource"]</c> entry,
        /// and <c>Default</c> when neither exists. Only a non-default source means persisted config touched it.
        /// Unknown shapes are treated as touched, so an unexpected version walks the item instead of hiding it.
        /// </summary>
        private static bool WasTouchedByPersistedConfig(object lazyItem)
        {
            try
            {
                var sources = FindField(lazyItem.GetType(), "sources");
                if (sources != null)
                {
                    var list = sources.GetValue(lazyItem) as IEnumerable;
                    if (list != null)
                    {
                        foreach (var source in list)
                        {
                            if (IsNonDefaultSource(source))
                            {
                                return true;
                            }
                        }

                        return false;
                    }
                }

                var itemProperties = ReadMember(lazyItem, "ItemProperties") as IDictionary<string, object>;
                if (itemProperties == null)
                {
                    return true;
                }

                object configSource;
                if (!itemProperties.TryGetValue("configSource", out configSource))
                {
                    return false;
                }

                return IsNonDefaultSource(configSource);
            }
            catch (Exception)
            {
                return true;
            }
        }

        private static bool IsNonDefaultSource(object source)
        {
            var name = source == null ? string.Empty : source.ToString();
            return name.Length > 0 && name != "Default" && name != "NotSet";
        }

        private static object Unwrap(object raw)
        {
            if (raw != null && raw.GetType().Name == PersistedValueWrapperTypeName)
            {
                return ReadMember(raw, "Value");
            }

            return raw;
        }

        private static string ElementKey(object element)
        {
            try
            {
                var method = element.GetType().GetMethod("GetKey", BindingFlags.Instance | BindingFlags.Public, null, Type.EmptyTypes, null);
                var key = method == null ? null : method.Invoke(element, null) as string;
                return string.IsNullOrEmpty(key) ? null : key;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// Copies the element's stored values. Other requests can materialize values concurrently, so a copy
        /// that collides with a write is retried, and an element that keeps failing yields nothing.
        /// </summary>
        private static List<KeyValuePair<object, object>> SnapshotStoredValues(object element)
        {
            var result = new List<KeyValuePair<object, object>>();
            var field = GetValuesField(element.GetType());

            if (field == null)
            {
                return result;
            }

            for (var attempt = 0; attempt < 3; attempt++)
            {
                result.Clear();

                try
                {
                    var values = field.GetValue(element) as IDictionary;
                    if (values == null)
                    {
                        return result;
                    }

                    foreach (DictionaryEntry entry in values)
                    {
                        result.Add(new KeyValuePair<object, object>(entry.Key, entry.Value));
                    }

                    return result;
                }
                catch (InvalidOperationException)
                {
                    // Collection modified mid-enumeration; try again.
                }
                catch (Exception)
                {
                    break;
                }
            }

            result.Clear();
            return result;
        }

        private static List<object> Snapshot(IEnumerable items)
        {
            var result = new List<object>();

            for (var attempt = 0; attempt < 3; attempt++)
            {
                result.Clear();

                try
                {
                    foreach (var item in items)
                    {
                        result.Add(item);
                    }

                    return result;
                }
                catch (InvalidOperationException)
                {
                    // Collection modified mid-enumeration; try again.
                }
                catch (Exception)
                {
                    break;
                }
            }

            result.Clear();
            return result;
        }

        private static FieldInfo GetValuesField(Type type)
        {
            return ValuesFields.GetOrAdd(type, t =>
            {
                for (var current = t; current != null; current = current.BaseType)
                {
                    if (current.Name != ConfigElementTypeName)
                    {
                        continue;
                    }

                    var field = current.GetField("values", BindingFlags.Instance | BindingFlags.NonPublic);
                    return field != null && typeof(IDictionary).IsAssignableFrom(field.FieldType) ? field : null;
                }

                return null;
            });
        }

        private static bool IsConfigElement(Type type)
        {
            return GetValuesField(type) != null;
        }

        private static bool IsConfigElementCollection(Type type)
        {
            for (var current = type; current != null; current = current.BaseType)
            {
                if (current.Name == ConfigElementCollectionTypeName)
                {
                    return true;
                }
            }

            return false;
        }

        private static FieldInfo FindField(Type type, string name)
        {
            for (var current = type; current != null; current = current.BaseType)
            {
                var field = current.GetField(name, InstanceAny | BindingFlags.DeclaredOnly);
                if (field != null)
                {
                    return field;
                }
            }

            return null;
        }

        /// <summary>Reads a property (any visibility, most-derived first) and returns null when it is absent.</summary>
        private static object ReadMember(object instance, string name)
        {
            if (instance == null)
            {
                return null;
            }

            for (var current = instance.GetType(); current != null; current = current.BaseType)
            {
                PropertyInfo property;
                try
                {
                    property = current.GetProperty(name, InstanceAny | BindingFlags.DeclaredOnly);
                }
                catch (AmbiguousMatchException)
                {
                    continue;
                }

                if (property != null && property.GetIndexParameters().Length == 0)
                {
                    try
                    {
                        return property.GetValue(instance, null);
                    }
                    catch (TargetInvocationException ex)
                    {
                        if (name == "Element")
                        {
                            throw ex.InnerException ?? ex;
                        }

                        return null;
                    }
                    catch (Exception)
                    {
                        return null;
                    }
                }
            }

            return null;
        }

        private static bool ReadBool(object instance, string name)
        {
            var value = ReadMember(instance, name);
            return value is bool && (bool)value;
        }

        private sealed class ReferenceComparer : IEqualityComparer<object>
        {
            public static readonly ReferenceComparer Instance = new ReferenceComparer();

            bool IEqualityComparer<object>.Equals(object x, object y)
            {
                return ReferenceEquals(x, y);
            }

            public int GetHashCode(object obj)
            {
                return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
            }
        }
    }
}
