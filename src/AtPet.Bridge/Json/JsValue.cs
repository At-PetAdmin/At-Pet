namespace AtPet.Bridge.Json;

/// <summary>
/// A JSON value as JavaScript sees it. Agents and the other At-Pet senders are JavaScript programs, and session
/// and event ids are hashes of JSON text, so numbers, key order and escaping have to come out the same here.
/// </summary>
/// <remarks><c>default</c> is both null and "not present"; the bridge treats them alike everywhere.</remarks>
internal union JsValue(string, double, bool, List<JsValue>, JsObject)
{
    /// <summary>What <c>if (value)</c> decides in JavaScript.</summary>
    public bool IsTruthy => this switch
    {
        string text => text.Length > 0,
        double number => number != 0,
        bool flag => flag,
        null => false,
        _ => true
    };

    /// <summary>Text for people and for comparisons: trimmed strings, plain numbers, compact JSON for the rest.</summary>
    public string ToText() => this switch
    {
        string text => JsText.Trim(text),
        null => "",
        _ => ToString()
    };

    /// <summary>The same characters as <c>JSON.stringify</c>.</summary>
    public override string ToString() => JsonText.Write(this);
}
