using System.Collections;
using System.Globalization;

namespace AtPet.Bridge.Json;

/// <summary>Enumerates like a JavaScript object: array indexes in ascending order, then other keys as inserted.</summary>
internal sealed class JsObject : IEnumerable<KeyValuePair<string, JsValue>>
{
    readonly OrderedDictionary<string, JsValue> members = [];
    bool hasIndexes;

    public JsValue this[string key]
    {
        get => members.GetValueOrDefault(key);
        set
        {
            members[key] = value;
            hasIndexes |= IsArrayIndex(key, out _);
        }
    }

    public IEnumerator<KeyValuePair<string, JsValue>> GetEnumerator() =>
        (hasIndexes ? members.OrderBy(member => IsArrayIndex(member.Key, out uint index) ? index : uint.MaxValue)
                    : members.AsEnumerable()).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    static bool IsArrayIndex(string key, out uint index)
    {
        index = 0;
        return key is [>= '0' and <= '9', ..] && (key[0] != '0' || key.Length == 1)
            && uint.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out index) && index != uint.MaxValue;
    }
}
