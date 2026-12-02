using System.Text;
using System.Text.Json;

namespace Notes.Features.Editor.Live;

/// <summary>
/// A change of a text, as a walk through all of it: keep the next characters, insert text, or delete the next characters. It is applied to a
/// text of exactly <see cref="BaseLength"/> characters (UTF-16, as the browser counts them). Two changes made at the same time on the same text
/// are brought after each other with <see cref="Transform"/>, which is how the edits of several pages are merged (the same as text-operation.ts,
/// the page's side).
/// </summary>
/// <remarks>
/// On the wire, a list of steps (as ot.js writes them): a positive number keeps that many characters, a negative one deletes that many, a string
/// is inserted.
/// </remarks>
public sealed class TextOperation
{
    /// <summary>One step: keep (positive) or delete (negative) characters, or insert <see cref="Insert"/> (then the count is 0).</summary>
    private readonly record struct Step(int Count, string? Insert)
    {
        public bool IsRetain => Insert is null && Count > 0;
        public bool IsDelete => Insert is null && Count < 0;
        public bool IsInsert => Insert is not null;
    }

    private readonly List<Step> _steps = [];

    /// <summary>The length of the text it is applied to.</summary>
    public int BaseLength { get; private set; }

    /// <summary>The length of the text it makes.</summary>
    public int TargetLength { get; private set; }

    /// <summary>Whether it changes nothing.</summary>
    public bool IsNoop => _steps.All(step => step.IsRetain);

    public TextOperation Retain(int count)
    {
        if (count <= 0)
            return this;
        BaseLength += count;
        TargetLength += count;
        if (_steps.Count > 0 && _steps[^1].IsRetain)
            _steps[^1] = new Step(_steps[^1].Count + count, null);
        else
            _steps.Add(new Step(count, null));
        return this;
    }

    public TextOperation Insert(string text)
    {
        if (text.Length == 0)
            return this;
        TargetLength += text.Length;
        // Inserts come before deletes at the same place, so that the same change is always written the same way
        if (_steps.Count > 0 && _steps[^1].IsInsert)
            _steps[^1] = new Step(0, _steps[^1].Insert + text);
        else if (_steps.Count > 0 && _steps[^1].IsDelete)
        {
            if (_steps.Count > 1 && _steps[^2].IsInsert)
                _steps[^2] = new Step(0, _steps[^2].Insert + text);
            else
                _steps.Insert(_steps.Count - 1, new Step(0, text));
        }
        else
            _steps.Add(new Step(0, text));
        return this;
    }

    public TextOperation Delete(int count)
    {
        if (count <= 0)
            return this;
        BaseLength += count;
        if (_steps.Count > 0 && _steps[^1].IsDelete)
            _steps[^1] = new Step(_steps[^1].Count - count, null);
        else
            _steps.Add(new Step(-count, null));
        return this;
    }

    /// <summary>The text with the change applied. Throws <see cref="ArgumentException"/> if it isn't of <see cref="BaseLength"/>.</summary>
    public string Apply(string text)
    {
        if (text.Length != BaseLength)
            throw new ArgumentException("The operation doesn't fit the length of the text.", nameof(text));

        StringBuilder result = new(TargetLength);
        int at = 0;
        foreach (Step step in _steps)
        {
            if (step.IsRetain)
            {
                _ = result.Append(text, at, step.Count);
                at += step.Count;
            }
            else if (step.IsInsert)
                _ = result.Append(step.Insert);
            else
                at -= step.Count;
        }

        return result.ToString();
    }

    /// <summary>
    /// Where a place in the text (a cursor) is once it is applied: moved by what is inserted before it (or at it) and deleted before it. The
    /// same as transformIndex in text-operation.ts.
    /// </summary>
    public int TransformIndex(int index)
    {
        int at = 0;
        int moved = index;
        foreach (Step step in _steps)
        {
            if (at > index)
                break;
            if (step.IsInsert)
                moved += step.Insert!.Length;
            else if (step.IsRetain)
                at += step.Count;
            else
            {
                moved -= Math.Min(-step.Count, index - at);
                at -= step.Count;
            }
        }

        return moved;
    }

    /// <summary>
    /// Whether applying it to the text cuts no character in two (a pair of UTF-16 surrogates, as the emoji are) and inserts none cut: the
    /// result can be written as UTF-8.
    /// </summary>
    public bool KeepsCharactersWhole(string text) => KeepsCharactersWhole(text.Length, offset => text[offset]);

    /// <inheritdoc cref="KeepsCharactersWhole(string)"/>
    public bool KeepsCharactersWhole(int length, Func<int, char> charAt)
    {
        int at = 0;
        foreach (Step step in _steps)
        {
            if (step.IsInsert)
            {
                if (!IsWellFormed(step.Insert!))
                    return false;
                continue;
            }

            at += Math.Abs(step.Count);
            if (at > 0 && at < length && char.IsHighSurrogate(charAt(at - 1)) && char.IsLowSurrogate(charAt(at)))
                return false;
        }

        return true;
    }

    /// <summary>The size of what it inserts as UTF-8 (each line break twice, for a file written with Windows line breaks).</summary>
    public long InsertedUtf8Bytes(bool countingLineBreaksTwice)
        => _steps.Where(step => step.IsInsert)
            .Sum(step => (long)Encoding.UTF8.GetByteCount(step.Insert!) + (countingLineBreaksTwice ? step.Insert!.Count(c => c == '\n') : 0));

    /// <summary>
    /// Where it changes the text it is applied to: from the first place it deletes or inserts at, to the end of what it last deletes or inserts
    /// at (both places in that text). Null if it changes nothing.
    /// </summary>
    public (int Start, int End)? ChangedRange()
    {
        int at = 0;
        int? start = null;
        int end = 0;
        foreach (Step step in _steps)
        {
            if (step.IsRetain)
            {
                at += step.Count;
                continue;
            }
            start ??= at;
            if (step.IsDelete)
                at -= step.Count;
            end = at;
        }

        return start is { } first ? (first, end) : null;
    }

    /// <summary>
    /// Applies it to a part of the text it is for, which starts at <paramref name="partStart"/> and holds all of <see cref="ChangedRange"/>:
    /// the part as the change leaves it.
    /// </summary>
    public string ApplyToPart(string part, int partStart)
    {
        int partEnd = partStart + part.Length;
        StringBuilder result = new(part.Length);
        int at = 0;
        foreach (Step step in _steps)
        {
            if (step.IsRetain)
            {
                // What of it lies in the part
                int from = Math.Max(at, partStart);
                int to = Math.Min(at + step.Count, partEnd);
                if (from < to)
                    _ = result.Append(part, from - partStart, to - from);
                at += step.Count;
            }
            else if (step.IsInsert)
            {
                if (at >= partStart && at <= partEnd)
                    _ = result.Append(step.Insert);
            }
            else
                at -= step.Count;
        }

        return result.ToString();
    }

    private static bool IsWellFormed(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                i++;
            else if (char.IsSurrogate(text[i]))
                return false;
        }

        return true;
    }

    /// <summary>
    /// Two changes of the same text, made at the same time: each changed so that it applies after the other, and both orders give the same
    /// text. Where both insert at the same place, <paramref name="first"/>'s text comes first.
    /// </summary>
    public static (TextOperation FirstAfterSecond, TextOperation SecondAfterFirst) Transform(TextOperation first, TextOperation second)
    {
        if (first.BaseLength != second.BaseLength)
            throw new ArgumentException("Both operations must be of the same text.");

        TextOperation firstPrime = new();
        TextOperation secondPrime = new();
        StepReader a = new(first._steps);
        StepReader b = new(second._steps);
        while (!a.Done || !b.Done)
        {
            if (a.Current is { IsInsert: true } insertA)
            {
                _ = firstPrime.Insert(insertA.Insert!);
                _ = secondPrime.Retain(insertA.Insert!.Length);
                a.Next();
                continue;
            }
            if (b.Current is { IsInsert: true } insertB)
            {
                _ = firstPrime.Retain(insertB.Insert!.Length);
                _ = secondPrime.Insert(insertB.Insert!);
                b.Next();
                continue;
            }

            // Both keep or delete what is left of the text, so both have a step here
            Step stepA = a.Current ?? throw new ArgumentException("The first operation is too short.");
            Step stepB = b.Current ?? throw new ArgumentException("The second operation is too short.");
            int count = Math.Min(Math.Abs(stepA.Count), Math.Abs(stepB.Count));
            if (stepA.IsRetain && stepB.IsRetain)
            {
                _ = firstPrime.Retain(count);
                _ = secondPrime.Retain(count);
            }
            else if (stepA.IsDelete && stepB.IsRetain)
                _ = firstPrime.Delete(count);
            else if (stepA.IsRetain && stepB.IsDelete)
                _ = secondPrime.Delete(count);
            // (Both delete it: it is gone for both)

            a.Take(count);
            b.Take(count);
        }

        return (firstPrime, secondPrime);
    }

    /// <summary>Goes through the steps, a part of a step at a time.</summary>
    private sealed class StepReader(List<Step> steps)
    {
        private int _index;
        private int _taken;

        public bool Done => _index >= steps.Count;

        public Step? Current => Done
            ? null
            : steps[_index] is { IsInsert: false } step ? new Step(step.Count > 0 ? step.Count - _taken : step.Count + _taken, null) : steps[_index];

        public void Next()
        {
            _index++;
            _taken = 0;
        }

        /// <summary>Takes characters of the current keep or delete, and goes on to the next step when it is used up.</summary>
        public void Take(int count)
        {
            _taken += count;
            if (_taken == Math.Abs(steps[_index].Count))
                Next();
        }
    }

    /// <summary>The steps as the page sends them, or null if they aren't such a list (or overflow).</summary>
    public static TextOperation? FromJson(JsonElement json)
    {
        if (json.ValueKind != JsonValueKind.Array)
            return null;
        TextOperation operation = new();
        try
        {
            foreach (JsonElement step in json.EnumerateArray())
            {
                switch (step.ValueKind)
                {
                    case JsonValueKind.String:
                        _ = operation.Insert(step.GetString()!);
                        break;
                    case JsonValueKind.Number when step.TryGetInt32(out int count) && count != 0:
                        _ = count > 0 ? operation.Retain(count) : operation.Delete(checked(-count));
                        break;
                    default:
                        return null;
                }
            }
        }
        catch (OverflowException)
        {
            return null;
        }

        return operation;
    }

    /// <summary>The steps as the page reads them.</summary>
    public object[] ToJson()
        => [.. _steps.Select(step => step.Insert is { } text ? (object)text : step.Count)];

    /// <summary>The change from one text to another: what lies between what both start and end with is replaced.</summary>
    public static TextOperation Between(string from, string to)
    {
        int start = 0;
        int most = Math.Min(from.Length, to.Length);
        while (start < most && from[start] == to[start])
            start++;
        int end = 0;
        while (end < most - start && from[from.Length - 1 - end] == to[to.Length - 1 - end])
            end++;
        // (Not between the two halves of a character)
        if (start > 0 && char.IsHighSurrogate(from[start - 1]))
            start--;
        if (end > 0 && char.IsLowSurrogate(from[from.Length - end]))
            end--;

        return new TextOperation()
            .Retain(start)
            .Delete(from.Length - start - end)
            .Insert(to[start..(to.Length - end)])
            .Retain(end);
    }
}
