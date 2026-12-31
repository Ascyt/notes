using Notes.Features.Fragments;

namespace Notes.Features.Components.DocumentedProperties;

/// <summary>A JSON that is written in the app, of which it is said below its editor what can be in it (<see cref="_DocumentedProperties"/>).</summary>
/// <param name="Name">What the address of the list calls it (<see cref="DocumentedPropertiesFragment"/>).</param>
/// <param name="Schema">Its JSON Schema, as JSON, which is the same for everyone and everywhere.</param>
public sealed record DescribedJson(string Name, Func<string> Schema);

/// <summary>What can be written in each <see cref="DescribedJson"/>, read from its schema the first time it is asked for, and then kept.</summary>
public sealed class DescribedJsons(IEnumerable<DescribedJson> all)
{
    private readonly Dictionary<string, Lazy<DocumentedProperty>> _byName = all.ToDictionary(json => json.Name,
        json => new Lazy<DocumentedProperty>(() => DocumentedProperty.Of(json.Schema())), StringComparer.Ordinal);

    /// <summary>Null if there is none of that name.</summary>
    public DocumentedProperty? Find(string? name)
        => name is not null && _byName.TryGetValue(name, out Lazy<DocumentedProperty>? whole) ? whole.Value : null;

    /// <summary>One that a page of the app has.</summary>
    public DocumentedProperty Get(string name)
        => Find(name) ?? throw new InvalidOperationException($"No JSON is described as \"{name}\" (AddDescribedJson)");
}

/// <summary>
/// The list of what can be in one of them (<c>?fragment=json-description&amp;of=</c>), once it is opened. It is documentation, and tells nothing of
/// the entry or of what is set, so everyone gets it.
/// </summary>
public sealed class DocumentedPropertiesFragment(DescribedJsons jsons) : IAppFragment
{
    public const string FragmentName = "json-description";

    /// <summary>Which one (<see cref="DescribedJson.Name"/>).</summary>
    public const string OfParameter = "of";

    public string Name => FragmentName;

    public FragmentView? ViewFor(HttpContext context)
        => context.Request.Query[OfParameter] is [var name] && jsons.Find(name) is { } whole
            ? new FragmentView("/Features/Components/DocumentedProperties/_DocumentedPropertyList.cshtml", whole.Properties)
            : null;
}

public static class DescribedJsonServices
{
    /// <summary>Registers a JSON that is written in the app, so that what can be in it can be listed below its editor.</summary>
    public static IServiceCollection AddDescribedJson(this IServiceCollection services, string name, Func<IServiceProvider, string> schema)
        => services.AddSingleton(provider => new DescribedJson(name, () => schema(provider)));
}
