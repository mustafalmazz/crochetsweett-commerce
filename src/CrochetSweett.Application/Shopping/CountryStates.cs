namespace CrochetSweett.Application.Shopping;

/// <summary>Adreste eyaletin zorunlu olduğu ülkeler (ABD, Kanada) ve eyaletleri. Adrese posta kısaltması yazılır ("CA").</summary>
public static class CountryStates
{
    /// <summary>50 eyalet, Washington DC ve ordu posta adresleri (APO/FPO). Porto Riko gibi bölgeler ülke listesinde ayrıdır.</summary>
    private static readonly IReadOnlyList<CountryState> UnitedStates =
    [
        new("AL", "Alabama"),
        new("AK", "Alaska"),
        new("AZ", "Arizona"),
        new("AR", "Arkansas"),
        new("CA", "California"),
        new("CO", "Colorado"),
        new("CT", "Connecticut"),
        new("DE", "Delaware"),
        new("DC", "District of Columbia"),
        new("FL", "Florida"),
        new("GA", "Georgia"),
        new("HI", "Hawaii"),
        new("ID", "Idaho"),
        new("IL", "Illinois"),
        new("IN", "Indiana"),
        new("IA", "Iowa"),
        new("KS", "Kansas"),
        new("KY", "Kentucky"),
        new("LA", "Louisiana"),
        new("ME", "Maine"),
        new("MD", "Maryland"),
        new("MA", "Massachusetts"),
        new("MI", "Michigan"),
        new("MN", "Minnesota"),
        new("MS", "Mississippi"),
        new("MO", "Missouri"),
        new("MT", "Montana"),
        new("NE", "Nebraska"),
        new("NV", "Nevada"),
        new("NH", "New Hampshire"),
        new("NJ", "New Jersey"),
        new("NM", "New Mexico"),
        new("NY", "New York"),
        new("NC", "North Carolina"),
        new("ND", "North Dakota"),
        new("OH", "Ohio"),
        new("OK", "Oklahoma"),
        new("OR", "Oregon"),
        new("PA", "Pennsylvania"),
        new("RI", "Rhode Island"),
        new("SC", "South Carolina"),
        new("SD", "South Dakota"),
        new("TN", "Tennessee"),
        new("TX", "Texas"),
        new("UT", "Utah"),
        new("VT", "Vermont"),
        new("VA", "Virginia"),
        new("WA", "Washington"),
        new("WV", "West Virginia"),
        new("WI", "Wisconsin"),
        new("WY", "Wyoming"),
        new("AA", "Armed Forces Americas"),
        new("AE", "Armed Forces Europe"),
        new("AP", "Armed Forces Pacific"),
    ];

    private static readonly IReadOnlyList<CountryState> Canada =
    [
        new("AB", "Alberta"),
        new("BC", "British Columbia"),
        new("MB", "Manitoba"),
        new("NB", "New Brunswick"),
        new("NL", "Newfoundland and Labrador"),
        new("NT", "Northwest Territories"),
        new("NS", "Nova Scotia"),
        new("NU", "Nunavut"),
        new("ON", "Ontario"),
        new("PE", "Prince Edward Island"),
        new("QC", "Quebec"),
        new("SK", "Saskatchewan"),
        new("YT", "Yukon"),
    ];

    /// <summary>Ülkenin eyaletleri; listeden seçilmesi gerekmeyen ülkelerde boş.</summary>
    public static IReadOnlyList<CountryState> For(string? countryCode) => countryCode?.Trim().ToUpperInvariant() switch
    {
        "US" => UnitedStates,
        "CA" => Canada,
        _ => [],
    };

    /// <summary>Kısaltma ya da adla bulur ("CA", "california").</summary>
    public static CountryState? Find(string? countryCode, string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? null
            : For(countryCode).FirstOrDefault(s => PlaceNames.Same(s.Code, value) || PlaceNames.Same(s.Name, value));
}

public sealed record CountryState(string Code, string Name);
