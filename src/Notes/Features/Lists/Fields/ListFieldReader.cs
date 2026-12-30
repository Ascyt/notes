using System.Text.Json;
using Notes.Features.Configuration;
using Notes.Features.Helpers;
using Notes.Features.Keywords;
using Notes.Features.Markdown.Fields;
using Notes.Features.Preferences.Options;

namespace Notes.Features.Lists.Fields;

/// <summary>Reads what a definition says about one field (docs/administration/lists.md, A field), for <see cref="ListDefinitionReader"/>.</summary>
internal sealed class ListFieldReader(ConfigTexts configTexts, ListTexts texts, ConfigProblems errors)
{
    public const string TypeKey = "type";
    public const string TitleKey = "title";
    public const string DescriptionKey = "description";
    public const string RequiredKey = "required";
    public const string ManyKey = "many";
    public const string DefaultKey = "default";
    public const string RenamedFromKey = "renamedFrom";
    public const string ColumnKey = "column";
    public const string OverflowKey = "overflow";
    public const string FixedWidthPercentKey = "fixedWidthPercent";
    public const string MinKey = "min";
    public const string MaxKey = "max";
    public const string ValuesKey = "values";
    public const string ToKey = "to";
    public const string ReferenceTypeKey = "referenceType";

    public const int MaxDescriptionLength = 1000;
    public const int MaxValues = 1000;
    public const int MaxValueLength = 255;
    public const int MaxDirectories = 100;
    public const int MaxDirectoryBytes = 4096;

    private static readonly string[] Keys =
    [
        TypeKey, TitleKey, DescriptionKey, RequiredKey, ManyKey, DefaultKey, RenamedFromKey, ColumnKey, OverflowKey, FixedWidthPercentKey, MinKey,
        MaxKey, ValuesKey, ToKey, ReferenceTypeKey
    ];

    /// <summary>What <c>overflow</c> can be, as it is written.</summary>
    public static readonly IReadOnlyDictionary<string, Overflow> Overflows
        = new Dictionary<string, Overflow> { ["cut"] = Overflow.Cut, ["wrap"] = Overflow.Wrap, ["scroll"] = Overflow.Scroll };

    /// <summary>Of a keyword, what a reference in a field can have too: the rest would do nothing there.</summary>
    public static readonly string[] ReferenceStyleKeys =
    [
        KeywordsParser.TypeKey, KeywordsParser.TitleKey, KeywordsParser.ColorKey, KeywordsParser.EditorColorKey, KeywordsParser.PreviewColorKey,
        KeywordsParser.InplaceColorKey
    ];

    /// <summary>The field, or null (and why is reported) if anything about it is wrong.</summary>
    public ListField? Read(string name, JsonElement element, string where)
    {
        int before = errors.Count;
        // "phone": "line" is the same as "phone": { "type": "line" }, and so for several types
        Dictionary<string, JsonElement>? properties = [];
        if (element.ValueKind == JsonValueKind.Object)
            properties = errors.ReadObject(element, where, Keys, required: [TypeKey]);
        else if (element.ValueKind is not (JsonValueKind.String or JsonValueKind.Array))
        {
            errors.Add(texts.NotAField(where));
            return null;
        }
        bool isOnlyType = element.ValueKind != JsonValueKind.Object;
        if (properties is null)
            return null;
        IReadOnlyList<ListFieldType> types = ReadTypes(isOnlyType ? element : properties[TypeKey], isOnlyType ? where : StrictJson.Join(where, TypeKey));
        if (errors.Count > before)
            return null;

        foreach (string key in properties.Keys.Where(key => !types.Any(type => IsFor(type, key))))
            errors.Add(texts.NotForTheType(StrictJson.Join(where, key), [.. types.Select(type => type.Name)]));
        if (errors.Count > before)
            return null;

        ListField field = new(name, types)
        {
            Title = ReadText(properties, TitleKey, where, OptionsParser.MaxTitleLength),
            Description = ReadText(properties, DescriptionKey, where, MaxDescriptionLength),
            IsRequired = ReadBoolean(properties, RequiredKey, where) ?? false,
            IsMany = ReadBoolean(properties, ManyKey, where) ?? false,
            RenamedFrom = ReadName(properties, RenamedFromKey, where),
            IsColumn = ReadBoolean(properties, ColumnKey, where) ?? true,
            Overflow = ReadOverflow(properties, where),
            FixedWidthPercent = ReadPercent(properties, FixedWidthPercentKey, where),
            Values = ReadList(properties, ValuesKey, MaxValues, where, IsValue, at => texts.NotAChoice(at, MaxValueLength)),
            To = ReadList(properties, ToKey, MaxDirectories, where, path => KeywordSources.IsPath(path, MaxDirectoryBytes), texts.NotADirectory),
            ReferenceStyle = ReadReferenceStyle(properties, where)
        };
        field = field with
        {
            Min = ReadLimit(properties, MinKey, field, where),
            Max = ReadLimit(properties, MaxKey, field, where)
        };
        if (field is { Min: { } min, Max: { } max } && min.Kind == max.Kind && ListFieldType.Compare(min.Value, max.Value) > 0)
            errors.Add(texts.MinAboveMax(StrictJson.Join(where, MinKey)));
        if (field.Has(ListFieldType.Choice) && !properties.ContainsKey(ValuesKey))
            errors.Add(texts.NeedsValues(where));
        // (What fits depends on all of the above)
        if (errors.Count == before)
            field = field with { Defaults = ReadDefaults(properties, field, where) };
        return errors.Count == before ? field : null;
    }

    private static bool IsFor(ListFieldType type, string key) => key switch
    {
        MinKey or MaxKey => type.HasLimits,
        ValuesKey => type == ListFieldType.Choice,
        ToKey or ReferenceTypeKey => type == ListFieldType.Reference,
        _ => true
    };

    /// <summary>One type, or a list of them. Nothing (and why is reported) if any is wrong.</summary>
    private List<ListFieldType> ReadTypes(JsonElement element, string where)
    {
        if (element.ValueKind != JsonValueKind.Array)
            return ReadType(element, where) is { } only ? [only] : [];
        List<ListFieldType> types = [];
        if (element.GetArrayLength() == 0)
            errors.Add(texts.EmptyList(where));
        else if (element.GetArrayLength() > ListFieldType.All.Count)
            errors.Add(configTexts.TooManyItems(where, ListFieldType.All.Count));
        else
            foreach ((int index, JsonElement item) in element.EnumerateArray().Index())
            {
                string at = $"{where}[{index}]";
                if (ReadType(item, at) is not { } type)
                    continue;
                if (types.Contains(type))
                    errors.Add(texts.ListedTwice(at));
                else
                    types.Add(type);
            }
        return types;
    }

    private ListFieldType? ReadType(JsonElement element, string where)
    {
        ListFieldType? type = element.ValueKind != JsonValueKind.String ? null
            : ListFieldType.All.FirstOrDefault(known => element.ValueEquals(known.Name));
        if (type is null)
            errors.Add(texts.NotAType(where, ListFieldType.All.Select(known => known.Name)));
        return type;
    }

    private string? ReadText(Dictionary<string, JsonElement> properties, string key, string where, int maxLength)
    {
        if (!properties.TryGetValue(key, out JsonElement element))
            return null;
        if (element.ValueKind == JsonValueKind.String && element.GetString() is { } text && OptionsParser.IsTitle(text, maxLength))
            return text;
        errors.Add(texts.NotATitle(StrictJson.Join(where, key), maxLength));
        return null;
    }

    private string? ReadName(Dictionary<string, JsonElement> properties, string key, string where)
    {
        if (!properties.TryGetValue(key, out JsonElement element))
            return null;
        if (element.ValueKind == JsonValueKind.String && element.GetString() is { } name && WrittenFields.IsName(name))
            return name;
        errors.Add(texts.NotAFieldName(StrictJson.Join(where, key), WrittenFields.MostInName));
        return null;
    }

    private bool? ReadBoolean(Dictionary<string, JsonElement> properties, string key, string where)
    {
        if (!properties.TryGetValue(key, out JsonElement element))
            return null;
        if (element.ValueKind is JsonValueKind.True or JsonValueKind.False)
            return element.GetBoolean();
        errors.Add(configTexts.NotABoolean(StrictJson.Join(where, key)));
        return null;
    }

    private Overflow ReadOverflow(Dictionary<string, JsonElement> properties, string where)
    {
        if (!properties.TryGetValue(OverflowKey, out JsonElement element))
            return Overflow.Cut;
        if (element.ValueKind == JsonValueKind.String && Overflows.TryGetValue(element.GetString()!, out Overflow overflow))
            return overflow;
        errors.Add(texts.NotAnOverflow(StrictJson.Join(where, OverflowKey), Overflows.Keys));
        return Overflow.Cut;
    }

    private double? ReadPercent(Dictionary<string, JsonElement> properties, string key, string where)
    {
        if (!properties.TryGetValue(key, out JsonElement element))
            return null;
        if (element.ValueKind == JsonValueKind.Number && element.TryGetDouble(out double percent) && percent is > 0 and <= 100)
            return percent;
        errors.Add(texts.NotAPercentage(StrictJson.Join(where, key)));
        return null;
    }

    /// <summary>A value as it is written in a file: a text, or what JSON has for values of one of its types (<c>5</c>, <c>true</c>). Null for anything else.</summary>
    private static string? WrittenOf(JsonElement value, ListField field) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Number when field.Types.Any(type => type.Kind == ValueKind.Number) => value.GetRawText(),
        JsonValueKind.True or JsonValueKind.False when field.Types.Any(type => type.Kind == ValueKind.Switch) => value.GetRawText(),
        _ => null
    };

    private FieldLimit? ReadLimit(Dictionary<string, JsonElement> properties, string key, ListField field, string where)
    {
        if (!properties.TryGetValue(key, out JsonElement element))
            return null;
        if (WrittenOf(element, field)?.Trim() is { } written && field.LimitOf(written, isMax: key == MaxKey) is { } limit)
            return limit;
        errors.Add(texts.NotAValue(StrictJson.Join(where, key), texts.IsNotA([.. field.Types.Where(type => type.HasLimits).Select(type => type.Name)])));
        return null;
    }

    /// <summary>What can be the whole value of a field that is one line.</summary>
    private static bool IsValue(string text) => OptionsParser.IsTitle(text, MaxValueLength) && text.Trim() == text;

    private List<string> ReadList(Dictionary<string, JsonElement> properties, string key, int max, string where, Func<string, bool> isAllowed,
        Func<string, string> problem)
    {
        List<string> list = [];
        if (!properties.TryGetValue(key, out JsonElement element))
            return list;
        where = StrictJson.Join(where, key);
        if (element.ValueKind != JsonValueKind.Array)
            errors.Add(configTexts.NotAnArray(where));
        else if (element.GetArrayLength() == 0)
            errors.Add(texts.EmptyList(where));
        else if (element.GetArrayLength() > max)
            errors.Add(configTexts.TooManyItems(where, max));
        else
            foreach ((int index, JsonElement item) in element.EnumerateArray().Index())
            {
                string at = $"{where}[{index}]";
                if (item.ValueKind != JsonValueKind.String || item.GetString() is not { } text || !isAllowed(text))
                    errors.Add(problem(at));
                else if (list.Contains(text))
                    errors.Add(texts.ListedTwice(at));
                else
                    list.Add(text);
            }
        return list;
    }

    private KeywordStyle ReadReferenceStyle(Dictionary<string, JsonElement> properties, string where)
    {
        if (!properties.TryGetValue(ReferenceTypeKey, out JsonElement element))
            return new KeywordStyle();
        where = StrictJson.Join(where, ReferenceTypeKey);
        // "inplace" is the same as { "type": "inplace" }
        if (element.ValueKind == JsonValueKind.String)
            return KeywordsParser.ParseStyle(new() { [KeywordsParser.TypeKey] = element }, where, errors, typeAt: where);
        return errors.ReadObject(element, where, ReferenceStyleKeys, required: []) is { } style
            ? KeywordsParser.ParseStyle(style, where, errors) : new KeywordStyle();
    }

    private List<string> ReadDefaults(Dictionary<string, JsonElement> properties, ListField field, string where)
    {
        List<string> defaults = [];
        if (!properties.TryGetValue(DefaultKey, out JsonElement element))
            return defaults;
        where = StrictJson.Join(where, DefaultKey);
        if (element.ValueKind == JsonValueKind.Array && field.IsMany)
            foreach ((int index, JsonElement value) in element.EnumerateArray().Index())
                Add(value, $"{where}[{index}]");
        else
            Add(element, where);
        return defaults;

        void Add(JsonElement value, string at)
        {
            if (WrittenOf(value, field) is not { } text)
                errors.Add(element.ValueKind == JsonValueKind.Array && !field.IsMany ? texts.OnlyOneDefault(at) : configTexts.NotAString(at));
            // (An empty one is an empty field, as without a default)
            else if (!string.IsNullOrWhiteSpace(text))
            {
                text = text.ReplaceLineEndings("\n").Trim();
                bool isLonger = field.IsWrittenLonger(text);
                if (field.MisfitOf(new FieldValue(field.Name, text, isLonger, 1, IsCut: false)) is { } misfit)
                    errors.Add(texts.NotAValue(at, texts.WhyNot(field, misfit)));
                else if (!FieldValue.IsReadBack(field.Name, text, isLonger))
                    errors.Add(texts.DefaultCantBeWritten(at));
                else
                    defaults.Add(text);
            }
        }
    }
}
