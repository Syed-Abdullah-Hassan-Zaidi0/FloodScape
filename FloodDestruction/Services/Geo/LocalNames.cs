namespace FloodDestruction.Services.Geo;

/// <summary>District names in Urdu, used as decoration beside the English names.</summary>
public static class LocalNames
{
    public static string Of(string code) => code switch
    {
        "larkana" => "لاڑکانہ", "sukkur" => "سکھر", "shikarpur" => "شکارپور", _ => "",
    };
}
