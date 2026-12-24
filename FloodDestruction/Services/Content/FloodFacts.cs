namespace FloodDestruction.Services.Content;

public sealed record Helpline(string Number, string Dial, string Name, string Use);

/// <summary>One flood year. Missing figures are null, because the source has no value for them.</summary>
public sealed record FloodYear(int Year, int Lives, int? Villages, int? AreaKm2, int? LossMillionUsd, string Story)
{
    /// <summary>The count covers only part of the season, because no final figure was found.</summary>
    public bool Partial { get; init; }
    public string? Title { get; init; }
    public string? Detail { get; init; }
    public string? Where { get; init; }
}

public sealed record Reference(string Name, string Url);

/// <summary>Facts shown on the information pages. Every figure comes from one of the listed references.</summary>
public static class FloodFacts
{
    public static readonly IReadOnlyList<Helpline> Helplines =
    [
        new("1736", "1736", "PDMA Sindh", "Provincial disaster authority. Flood emergencies anywhere in Sindh."),
        new("115", "115", "Edhi", "Ambulance"),
        new("1020", "1020", "Chhipa", "Ambulance"),
        new("15", "15", "Sindh Police", "Danger to people or property"),
        new("051 111 157 157", "+9251111157157", "NDMA Islamabad", "National disaster authority. Office line, not a rescue line."),
    ];

    /// <summary>1950 to 2022: Federal Flood Commission table in the NDMA report. Later years: NDMA season reports.</summary>
    public static readonly IReadOnlyList<FloodYear> Floods =
    [
        new(1950, 2190, 10000, 17920, 488, "The deadliest flood in the official record.")
        {
            Title = "The deadliest on record", Where = "Pakistan, three years after independence",
            Detail = "More people died than in 2010 or 2022, although only about a ninth as much land was flooded as in 2010. 10,000 villages were affected.",
        },
        new(1955, 679, 6945, 20480, 378, "The Sutlej reached a record 597,000 cusecs at Sulemanki on 8 October, late in the season."),
        new(1956, 160, 11609, 74406, 318, "The Indus set a record of 981,000 cusecs at Kotri, the last barrage before the sea, on 14 August."),
        new(1957, 83, 4498, 16003, 301, "On 26 August the Chenab reached 1,100,000 cusecs at Marala."),
        new(1959, 88, 3902, 10424, 234, "The Chenab reached a record 943,225 cusecs at Trimmu on 8 July."),
        new(1973, 474, 9719, 41472, 5134, "The rivers of Punjab peaked at Panjnad on 17 August with a record 802,516 cusecs.")
        {
            Title = "Punjab's rivers arrive together", Where = "Punjab and Sindh",
            Detail = "At Panjnad, where the rivers of Punjab meet before they join the Indus, the flow reached a record 802,516 cusecs on 17 August. Direct losses of US$5.1 billion were the highest of any flood before 2010.",
        },
        new(1975, 126, 8628, 34931, 684, "Nearly 35,000 km² were flooded, two years after the 1973 disaster."),
        new(1976, 425, 18390, 81920, 3485, "The Indus set records at both Guddu and Sukkur on 15 August.")
        {
            Title = "The highest Indus at Sukkur", Where = "Upper Sindh",
            Detail = "On 15 August the Indus set records at both barrages of upper Sindh: 1,199,672 cusecs at Guddu and 1,166,574 at Sukkur. The 2010 flood came close to the Sukkur record but did not pass it. 18,390 villages were affected.",
        },
        new(1977, 848, 2185, 4657, 338, "848 people died although the flooded area was small."),
        new(1978, 393, 9199, 30597, 2227, "The Kabul river reached 150,680 cusecs at Warsak on 8 July, a record until 2010."),
        new(1981, 82, 2071, 4191, 299, "A smaller flood, with 2,071 villages affected."),
        new(1983, 39, 643, 1882, 135, "One of the smallest floods in the table."),
        new(1984, 42, 251, 1093, 75, "The smallest flooded area with a recorded value."),
        new(1988, 508, 100, 6144, 858, "The Ravi set records at Balloki on 28 September (389,845 cusecs) and at Sidhnai on 2 October."),
        new(1992, 1008, 13208, 38758, 3010, "The Jhelum reached 933,000 cusecs at Mangla on 10 September.")
        {
            Title = "Jhelum and Chenab in two days", Where = "Azad Kashmir and Punjab",
            Detail = "Heavy September rain in the mountains sent a record 933,000 cusecs down the Jhelum at Mangla on 10 September. The Chenab followed with a record 948,530 at Qadirabad the next day. More than a thousand people died.",
        },
        new(1994, 431, 1622, 5568, 843, "431 people died and 1,622 villages were affected."),
        new(1995, 591, 6852, 16686, 376, "591 people died and 6,852 villages were affected."),
        new(2010, 1985, 17553, 160000, 10056, "Rain 84% above normal. A flood wave travelled the whole length of the Indus.")
        {
            Title = "The Indus fills its whole valley", Where = "All provinces",
            Detail = "More than 200 mm of rain fell on Khyber Pakhtunkhwa and Punjab in four days at the end of July. The flood wave took weeks to reach the sea. Sukkur Barrage saw 1,131,000 cusecs. On 6 August the river broke the Tori Bund upstream of Sukkur and flooded land far from its bed, as far as Dadu district. About 20 million people were affected.",
        },
        new(2011, 516, 38700, 27581, 3730, "Record rain on Sindh. More villages were affected than in any other year.")
        {
            Title = "Rain floods Sindh a year later", Where = "Sindh",
            Detail = "This time the river was not the cause. Between 11 August and 14 September Sindh received its highest rainfall on record. 16 districts were flooded, and 38,700 villages were affected, more than in any other year of the table.",
        },
        new(2012, 571, 14159, 4746, 2640, "September rain hit northern Sindh, southern Punjab and Khyber Pakhtunkhwa."),
        new(2013, 333, 8297, 4483, 2000, "333 people died and 8,297 villages were affected."),
        new(2014, 367, 4065, 9779, 440, "Heavy September rain flooded the Jhelum and the Chenab in Azad Kashmir and Punjab."),
        new(2015, 238, 4634, 2877, 170, "238 people died and 4,634 villages were affected."),
        new(2016, 153, 43, null, 6, "Mostly flash floods. No flooded area was recorded."),
        new(2017, 172, null, null, null, "172 people died. The table has no other figures."),
        new(2018, 88, null, null, null, "88 people died. The table has no other figures."),
        new(2019, 235, null, null, null, "235 people died. The table has no other figures."),
        new(2020, 409, null, null, null, "Karachi received 484 mm of rain in August, the most in about 90 years.")
        {
            Title = "Karachi under water", Where = "Karachi, Sindh",
            Detail = "484 mm of rain fell on Karachi in August, the most in about 90 years. One day alone brought more than 220 mm. Blocked and undersized drains could not carry it away, and at least 41 people died in the city.",
        },
        new(2021, 198, null, null, null, "198 people died. The table has no other figures."),
        new(2022, 1739, null, 85000, 30000, "Rain 175% above normal. 33 million people were affected.")
        {
            Title = "The sky, not the river", Where = "Sindh and Balochistan above all",
            Detail = "Weeks of extreme rain fell on the south in July and August, and hill torrents from the Kirthar range reached Larkana, Sukkur, Jacobabad and Dadu. The Indus itself stayed far below its records: Sukkur Barrage peaked at 580,000 cusecs. Water stood on flat land with nowhere to go, and Manchar Lake had to be cut open to save Sehwan and Dadu.",
        },
        new(2023, 196, null, null, null, "The Sutlej flooded several hundred villages in Punjab in August. The count is from a report during the season.") { Partial = true },
        new(2024, 215, null, null, null, "Monsoon rain displaced more than 140,000 people by September. The count covers 1 July to 19 August.") { Partial = true },
        new(2025, 1037, null, null, 2900, "Cloudbursts in the north, then the Sutlej, Ravi and Chenab flooded Punjab.")
        {
            Title = "Cloudbursts, then three rivers", Where = "Khyber Pakhtunkhwa and Punjab",
            Detail = "On 15 August a cloudburst over Buner sent flash floods through the valleys and killed more than 200 people in that district. Later that month the Sutlej, Ravi and Chenab flooded Punjab together. About 6.9 million people were affected and nearly 230,000 houses damaged.",
        },
        new(2026, 199, null, null, null, "A milder season: 199 deaths between 26 June and 30 September."),
    ];

    public static readonly IReadOnlyList<Reference> HistorySources =
    [
        new("NDMA: Assessing Impacts of Floods in Pakistan 2010 to 2024 (table by the Federal Flood Commission)", "https://www.ndma.gov.pk/storage/publications/September2025/KHBZlFM1dMY41qv8z6wl.pdf"),
        new("Federal Flood Commission: Annual Flood Report 2016", "https://ffc.gov.pk/wp-content/uploads/2019/02/Annual-Flood-Report-2016.pdf"),
        new("NDMA: monsoon situation reports", "https://www.ndma.gov.pk/sitreps"),
        new("World Bank: 2022 damage assessment", "https://www.worldbank.org/en/news/press-release/2022/10/28/pakistan-flood-damages-and-economic-losses-over-usd-30-billion-and-reconstruction-needs-over-usd-16-billion-new-assessme"),
        new("World Weather Attribution: 2022 rainfall study", "https://www.worldweatherattribution.org/climate-change-likely-increased-extreme-monsoon-rainfall-flooding-highly-vulnerable-communities-in-pakistan/"),
        new("Triple Frontiers: 2025 floods, final NDMA figures", "https://www.triplefrontiers.com/world/pakistan-monsoon-floods-2025/"),
        new("Wikipedia: floods of 2011 (Sindh) and 2020 (Karachi)", "https://en.wikipedia.org/wiki/List_of_floods_in_Pakistan"),
    ];

    public static readonly IReadOnlyList<Reference> SafetySources =
    [
        new("WHO: how to protect your health in a flood", "https://www.who.int/news-room/questions-and-answers/item/how-do-i-protect-my-health-in-a-flood"),
        new("CDC: how to make water safe in an emergency", "https://www.cdc.gov/water-emergency/about/index.html"),
        new("Ready.gov: floods", "https://www.ready.gov/floods"),
        new("Ready.gov: emergency kit", "https://www.ready.gov/kit"),
        new("US National Weather Service: turn around, don't drown", "https://www.weather.gov/safety/flood-turn-around-dont-drown"),
    ];
}
