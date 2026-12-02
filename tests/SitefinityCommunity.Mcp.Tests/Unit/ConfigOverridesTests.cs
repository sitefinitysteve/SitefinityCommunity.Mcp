using SitefinityCommunity.Mcp.SitefinityPlugin;
using FakeSf = SitefinityCommunity.Mcp.Tests.Unit.FakeSitefinityConfig;

namespace SitefinityCommunity.Mcp.Tests.Unit;

/// <summary>
/// The plugin's overrides-only config walk (McpConfigOverrides), compiled in from the plugin source and run
/// against fakes that copy the shape of Sitefinity 15.4's config model: a private <c>values</c> dictionary on
/// <c>ConfigElement</c>, the internal <c>PersistedValueWrapper</c>, and collections exposing <c>Items</c>
/// of plain and lazy items.
/// </summary>
[Trait("Category", "Unit")]
public sealed class ConfigOverridesTests
{
    [Fact]
    public void Walk_ReportsOverridesAtEveryDepth_AndSuppressesDefaults()
    {
        var section = BuildSection(out var untouchedLazy);

        var found = Collect(section, out var skipped);

        Assert.Equal(
            new[]
            {
                "mobileApp.androidVersion",
                "mobileApp.enabled",
                "mobileApp.iosVersion",
                "providers[custom].url",
                "providers[sql].timeout",
                "siteName",
            },
            found.OrderBy(p => p, StringComparer.Ordinal).ToArray());

        Assert.True(skipped > 0);
        Assert.Equal(0, untouchedLazy.LoadCount);
    }

    [Fact]
    public void Walk_ReportsTopLevelOverride()
    {
        Assert.Contains("siteName", Collect(BuildSection(out _), out _));
    }

    [Fact]
    public void Walk_ReportsOverridesInsideNestedElement_EvenThoughItsSourceReadsDefault()
    {
        var section = BuildSection(out _);
        var mobileApp = (FakeSf.ConfigElement)section.GetStored("mobileApp")!;

        // The trap that caused the bug: the nested element inherits Default from the section.
        Assert.Equal(FakeSf.ConfigSource.Default, mobileApp.Source);

        var found = Collect(section, out _);

        Assert.Contains("mobileApp.enabled", found);
        Assert.Contains("mobileApp.iosVersion", found);
        Assert.Contains("mobileApp.androidVersion", found);
        Assert.DoesNotContain("mobileApp.pollSeconds", found);
    }

    [Fact]
    public void Walk_ReportsOverridesInsideCollectionItems()
    {
        var found = Collect(BuildSection(out _), out _);

        Assert.Contains("providers[sql].timeout", found);
        Assert.Contains("providers[custom].url", found);
        Assert.DoesNotContain("providers[sql].name", found);
    }

    [Fact]
    public void Walk_SuppressesUntouchedDefaults()
    {
        var found = Collect(BuildSection(out var untouchedLazy), out _);

        Assert.DoesNotContain("debug", found);
        Assert.DoesNotContain("restored", found);
        Assert.DoesNotContain(found, p => p.StartsWith("providers[builtin]", StringComparison.Ordinal));
        Assert.Equal(0, untouchedLazy.LoadCount);
    }

    [Fact]
    public void Walk_ReportsOwnerAndPropertyNameForEachOverride()
    {
        var section = BuildSection(out _);
        var mobileApp = section.GetStored("mobileApp");
        var visits = new List<(object Owner, string Name, string Path)>();

        McpConfigOverrides.Walk(section, 12, (owner, name, path) => visits.Add((owner, name, path)), null);

        var enabled = visits.Single(v => v.Path == "mobileApp.enabled");
        Assert.Same(mobileApp, enabled.Owner);
        Assert.Equal("enabled", enabled.Name);
    }

    [Theory]
    [InlineData(FakeSf.ConfigSource.FileSystem, false, true)]
    [InlineData(FakeSf.ConfigSource.Database, false, true)]
    [InlineData(FakeSf.ConfigSource.Import, false, true)]
    [InlineData(FakeSf.ConfigSource.Default, false, false)]
    [InlineData(FakeSf.ConfigSource.NotSet, false, false)]
    [InlineData(FakeSf.ConfigSource.Database, true, false)]
    public void IsOverride_FollowsTheWrapperSource(FakeSf.ConfigSource source, bool restoreToDefault, bool expected)
    {
        var wrapper = new FakeSf.PersistedValueWrapper("x", source) { RestoreToDefault = restoreToDefault };

        Assert.Equal(expected, McpConfigOverrides.IsOverride(wrapper));
    }

    [Fact]
    public void IsOverride_IsFalseForUnwrappedValues()
    {
        Assert.False(McpConfigOverrides.IsOverride("Prod"));
        Assert.False(McpConfigOverrides.IsOverride(null!));
    }

    [Fact]
    public void CanTrack_RequiresTheValuesDictionary()
    {
        Assert.True(McpConfigOverrides.CanTrack(new FakeSf.ConfigElement(null)));
        Assert.False(McpConfigOverrides.CanTrack(new object()));
    }

    private static List<string> Collect(object section, out int skipped)
    {
        var found = new List<string>();
        var skippedCount = 0;

        McpConfigOverrides.Walk(section, 12, (_, _, path) => found.Add(path), () => skippedCount++);

        skipped = skippedCount;
        return found;
    }

    /// <summary>
    /// A section shaped like the MedportalConfig repro: a persisted top-level value, a nested element
    /// (MobileApp) with persisted leaves next to a code default, and a dictionary holding a modified plain
    /// item, an untouched lazy default item, and a lazy item that came from the database.
    /// </summary>
    private static FakeSf.ConfigElement BuildSection(out FakeSf.ConfigElementLazyItem untouchedLazy)
    {
        var section = new FakeSf.ConfigElement(null) { OwnSource = FakeSf.ConfigSource.Default };

        // (a) top-level override, plus defaults that must stay hidden.
        section.Persist("siteName", "Prod", FakeSf.ConfigSource.FileSystem);
        section.SetPlain("debug", false);
        section.Persist("restored", "x", FakeSf.ConfigSource.Database, restoreToDefault: true);

        // (b) nested element: created lazily (unwrapped, own Source NotSet -> inherits Default).
        var mobileApp = new FakeSf.ConfigElement(section);
        section.SetPlain("mobileApp", mobileApp);
        mobileApp.Persist("enabled", true, FakeSf.ConfigSource.Database);
        mobileApp.Persist("iosVersion", "4.0.9", FakeSf.ConfigSource.Database);
        mobileApp.Persist("androidVersion", "4.0.9", FakeSf.ConfigSource.Database);
        mobileApp.SetPlain("pollSeconds", 30);

        // (c) collection items.
        var providers = new FakeSf.ConfigElementDictionary(section);
        section.SetPlain("providers", providers);

        var sql = new FakeSf.ConfigElement(providers) { Key = "sql" };
        sql.SetPlain("name", "sql");
        sql.Persist("timeout", 60, FakeSf.ConfigSource.FileSystem);
        providers.Add(new FakeSf.ConfigElementItem("sql", sql));

        var builtin = new FakeSf.ConfigElement(providers) { Key = "builtin" };
        builtin.Persist("leaked", "should never be read", FakeSf.ConfigSource.Database);
        untouchedLazy = new FakeSf.ConfigElementLazyItem("builtin", builtin, sources: new[] { FakeSf.ConfigSource.Default });
        providers.Add(untouchedLazy);

        var custom = new FakeSf.ConfigElement(providers) { Key = "custom" };
        custom.Persist("url", "https://example.test", FakeSf.ConfigSource.Database);
        var customItem = new FakeSf.ConfigElementLazyItem("custom", custom, sources: null);
        customItem.ItemProperties["configSource"] = FakeSf.ConfigSource.Database;
        providers.Add(customItem);

        return section;
    }
}

/// <summary>
/// Minimal stand-ins for Sitefinity's config types. Type and member names matter: the plugin finds them
/// by name, exactly as on the decompiled 15.4 assemblies.
/// </summary>
public static class FakeSitefinityConfig
{
    public enum ConfigSource
    {
        NotSet,
        Default,
        FileSystem,
        Database,
        Import,
    }

    public sealed class ConfigProperty
    {
        public ConfigProperty(string name)
        {
            this.Name = name;
        }

        public string Name { get; }
    }

    public class ConfigElement
    {
        private readonly Dictionary<ConfigProperty, object> values = new();

        public ConfigElement(ConfigElement? parent)
        {
            this.Parent = parent;
        }

        public void Persist(string name, object value, ConfigSource source, bool restoreToDefault = false)
        {
            this.values[new ConfigProperty(name)] = new PersistedValueWrapper(value, source) { RestoreToDefault = restoreToDefault };
        }

        public void SetPlain(string name, object value)
        {
            this.values[new ConfigProperty(name)] = value;
        }

        public object? GetStored(string name)
        {
            return this.values.Single(v => v.Key.Name == name).Value;
        }

        public string? GetKey()
        {
            return this.Key;
        }

        public ConfigElement? Parent { get; }

        public string? Key { get; set; }

        public ConfigSource OwnSource { get; set; }

        /// <summary>Same fallback as Sitefinity's getter: NotSet inherits the parent's source.</summary>
        public ConfigSource Source => this.OwnSource == ConfigSource.NotSet && this.Parent != null ? this.Parent.Source : this.OwnSource;
    }

    public abstract class ConfigElementCollection : ConfigElement
    {
        protected ConfigElementCollection(ConfigElement parent)
            : base(parent)
        {
        }

        protected internal abstract IEnumerable<ConfigElementItem> Items { get; }
    }

    public sealed class ConfigElementDictionary : ConfigElementCollection
    {
        private readonly List<ConfigElementItem> items = new();

        public ConfigElementDictionary(ConfigElement parent)
            : base(parent)
        {
        }

        public void Add(ConfigElementItem item)
        {
            this.items.Add(item);
        }

        protected internal override IEnumerable<ConfigElementItem> Items => this.items;
    }

    public class ConfigElementItem
    {
        protected readonly ConfigElement element;

        public ConfigElementItem(string key, ConfigElement element)
        {
            this.Key = key;
            this.element = element;
        }

        public virtual ConfigElement Element => this.element;

        public string Key { get; }

        public virtual bool IsLazy => false;

        public virtual bool IsLoaded => true;

        public bool IsDeleted { get; set; }

        public IDictionary<string, object> ItemProperties { get; } = new Dictionary<string, object>();
    }

    public sealed class ConfigElementLazyItem : ConfigElementItem
    {
        private readonly IList<ConfigSource>? sources;

        public ConfigElementLazyItem(string key, ConfigElement element, IEnumerable<ConfigSource>? sources)
            : base(key, element)
        {
            this.sources = sources?.ToList();
        }

        public override ConfigElement Element
        {
            get
            {
                this.LoadCount++;
                return this.element;
            }
        }

        public override bool IsLazy => true;

        public override bool IsLoaded => this.LoadCount > 0;

        public int LoadCount { get; private set; }
    }

    public sealed class PersistedValueWrapper
    {
        public PersistedValueWrapper(object value, ConfigSource source)
        {
            this.Value = value;
            this.Source = source;
        }

        public object Value { get; set; }

        public ConfigSource Source { get; private set; }

        internal bool RestoreToDefault { get; set; }
    }
}
