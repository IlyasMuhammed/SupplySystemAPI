namespace SMS.Modules.Lookups.Data;

/// <summary>
/// One default IANA time zone per country (the capital's / most populous zone). Used only to fill a country that has no
/// default time zone yet; a zone a super admin has set is never overwritten. Countries that span several zones get the
/// capital's zone and can be changed on the Countries page.
/// </summary>
internal static class CountryTimezones
{
    internal static readonly (string Code, string Name, string Timezone)[] All =
    [
        ("AF", "Afghanistan", "Asia/Kabul"), ("AL", "Albania", "Europe/Tirane"), ("DZ", "Algeria", "Africa/Algiers"),
        ("AD", "Andorra", "Europe/Andorra"), ("AO", "Angola", "Africa/Luanda"), ("AG", "Antigua and Barbuda", "America/Antigua"),
        ("AR", "Argentina", "America/Argentina/Buenos_Aires"), ("AM", "Armenia", "Asia/Yerevan"), ("AU", "Australia", "Australia/Sydney"),
        ("AT", "Austria", "Europe/Vienna"), ("AZ", "Azerbaijan", "Asia/Baku"), ("BS", "Bahamas", "America/Nassau"),
        ("BH", "Bahrain", "Asia/Bahrain"), ("BD", "Bangladesh", "Asia/Dhaka"), ("BB", "Barbados", "America/Barbados"),
        ("BY", "Belarus", "Europe/Minsk"), ("BE", "Belgium", "Europe/Brussels"), ("BZ", "Belize", "America/Belize"),
        ("BJ", "Benin", "Africa/Porto-Novo"), ("BT", "Bhutan", "Asia/Thimphu"), ("BO", "Bolivia", "America/La_Paz"),
        ("BA", "Bosnia and Herzegovina", "Europe/Sarajevo"), ("BW", "Botswana", "Africa/Gaborone"), ("BR", "Brazil", "America/Sao_Paulo"),
        ("BN", "Brunei", "Asia/Brunei"), ("BG", "Bulgaria", "Europe/Sofia"), ("BF", "Burkina Faso", "Africa/Ouagadougou"),
        ("BI", "Burundi", "Africa/Bujumbura"), ("KH", "Cambodia", "Asia/Phnom_Penh"), ("CM", "Cameroon", "Africa/Douala"),
        ("CA", "Canada", "America/Toronto"), ("CV", "Cape Verde", "Atlantic/Cape_Verde"), ("CF", "Central African Republic", "Africa/Bangui"),
        ("TD", "Chad", "Africa/Ndjamena"), ("CL", "Chile", "America/Santiago"), ("CN", "China", "Asia/Shanghai"),
        ("CO", "Colombia", "America/Bogota"), ("KM", "Comoros", "Indian/Comoro"), ("CG", "Congo", "Africa/Brazzaville"),
        ("CD", "Democratic Republic of the Congo", "Africa/Kinshasa"), ("CR", "Costa Rica", "America/Costa_Rica"),
        ("CI", "Cote d'Ivoire", "Africa/Abidjan"), ("HR", "Croatia", "Europe/Zagreb"), ("CU", "Cuba", "America/Havana"),
        ("CY", "Cyprus", "Asia/Nicosia"), ("CZ", "Czech Republic", "Europe/Prague"), ("DK", "Denmark", "Europe/Copenhagen"),
        ("DJ", "Djibouti", "Africa/Djibouti"), ("DM", "Dominica", "America/Dominica"), ("DO", "Dominican Republic", "America/Santo_Domingo"),
        ("EC", "Ecuador", "America/Guayaquil"), ("EG", "Egypt", "Africa/Cairo"), ("SV", "El Salvador", "America/El_Salvador"),
        ("GQ", "Equatorial Guinea", "Africa/Malabo"), ("ER", "Eritrea", "Africa/Asmara"), ("EE", "Estonia", "Europe/Tallinn"),
        ("SZ", "Eswatini", "Africa/Mbabane"), ("ET", "Ethiopia", "Africa/Addis_Ababa"), ("FJ", "Fiji", "Pacific/Fiji"),
        ("FI", "Finland", "Europe/Helsinki"), ("FR", "France", "Europe/Paris"), ("GA", "Gabon", "Africa/Libreville"),
        ("GM", "Gambia", "Africa/Banjul"), ("GE", "Georgia", "Asia/Tbilisi"), ("DE", "Germany", "Europe/Berlin"),
        ("GH", "Ghana", "Africa/Accra"), ("GR", "Greece", "Europe/Athens"), ("GD", "Grenada", "America/Grenada"),
        ("GT", "Guatemala", "America/Guatemala"), ("GN", "Guinea", "Africa/Conakry"), ("GW", "Guinea-Bissau", "Africa/Bissau"),
        ("GY", "Guyana", "America/Guyana"), ("HT", "Haiti", "America/Port-au-Prince"), ("HN", "Honduras", "America/Tegucigalpa"),
        ("HK", "Hong Kong", "Asia/Hong_Kong"), ("HU", "Hungary", "Europe/Budapest"), ("IS", "Iceland", "Atlantic/Reykjavik"),
        ("IN", "India", "Asia/Kolkata"), ("ID", "Indonesia", "Asia/Jakarta"), ("IR", "Iran", "Asia/Tehran"),
        ("IQ", "Iraq", "Asia/Baghdad"), ("IE", "Ireland", "Europe/Dublin"), ("IL", "Israel", "Asia/Jerusalem"),
        ("IT", "Italy", "Europe/Rome"), ("JM", "Jamaica", "America/Jamaica"), ("JP", "Japan", "Asia/Tokyo"),
        ("JO", "Jordan", "Asia/Amman"), ("KZ", "Kazakhstan", "Asia/Almaty"), ("KE", "Kenya", "Africa/Nairobi"),
        ("KI", "Kiribati", "Pacific/Tarawa"), ("KP", "North Korea", "Asia/Pyongyang"), ("KR", "South Korea", "Asia/Seoul"),
        ("XK", "Kosovo", "Europe/Belgrade"), ("KW", "Kuwait", "Asia/Kuwait"), ("KG", "Kyrgyzstan", "Asia/Bishkek"),
        ("LA", "Laos", "Asia/Vientiane"), ("LV", "Latvia", "Europe/Riga"), ("LB", "Lebanon", "Asia/Beirut"),
        ("LS", "Lesotho", "Africa/Maseru"), ("LR", "Liberia", "Africa/Monrovia"), ("LY", "Libya", "Africa/Tripoli"),
        ("LI", "Liechtenstein", "Europe/Vaduz"), ("LT", "Lithuania", "Europe/Vilnius"), ("LU", "Luxembourg", "Europe/Luxembourg"),
        ("MO", "Macau", "Asia/Macau"), ("MG", "Madagascar", "Indian/Antananarivo"), ("MW", "Malawi", "Africa/Blantyre"),
        ("MY", "Malaysia", "Asia/Kuala_Lumpur"), ("MV", "Maldives", "Indian/Maldives"), ("ML", "Mali", "Africa/Bamako"),
        ("MT", "Malta", "Europe/Malta"), ("MH", "Marshall Islands", "Pacific/Majuro"), ("MR", "Mauritania", "Africa/Nouakchott"),
        ("MU", "Mauritius", "Indian/Mauritius"), ("MX", "Mexico", "America/Mexico_City"), ("FM", "Micronesia", "Pacific/Pohnpei"),
        ("MD", "Moldova", "Europe/Chisinau"), ("MC", "Monaco", "Europe/Monaco"), ("MN", "Mongolia", "Asia/Ulaanbaatar"),
        ("ME", "Montenegro", "Europe/Podgorica"), ("MA", "Morocco", "Africa/Casablanca"), ("MZ", "Mozambique", "Africa/Maputo"),
        ("MM", "Myanmar", "Asia/Yangon"), ("NA", "Namibia", "Africa/Windhoek"), ("NR", "Nauru", "Pacific/Nauru"),
        ("NP", "Nepal", "Asia/Kathmandu"), ("NL", "Netherlands", "Europe/Amsterdam"), ("NZ", "New Zealand", "Pacific/Auckland"),
        ("NI", "Nicaragua", "America/Managua"), ("NE", "Niger", "Africa/Niamey"), ("NG", "Nigeria", "Africa/Lagos"),
        ("MK", "North Macedonia", "Europe/Skopje"), ("NO", "Norway", "Europe/Oslo"), ("OM", "Oman", "Asia/Muscat"),
        ("PK", "Pakistan", "Asia/Karachi"), ("PW", "Palau", "Pacific/Palau"), ("PS", "Palestine", "Asia/Gaza"),
        ("PA", "Panama", "America/Panama"), ("PG", "Papua New Guinea", "Pacific/Port_Moresby"), ("PY", "Paraguay", "America/Asuncion"),
        ("PE", "Peru", "America/Lima"), ("PH", "Philippines", "Asia/Manila"), ("PL", "Poland", "Europe/Warsaw"),
        ("PT", "Portugal", "Europe/Lisbon"), ("PR", "Puerto Rico", "America/Puerto_Rico"), ("QA", "Qatar", "Asia/Qatar"),
        ("RO", "Romania", "Europe/Bucharest"), ("RU", "Russia", "Europe/Moscow"), ("RW", "Rwanda", "Africa/Kigali"),
        ("KN", "Saint Kitts and Nevis", "America/St_Kitts"), ("LC", "Saint Lucia", "America/St_Lucia"),
        ("VC", "Saint Vincent and the Grenadines", "America/St_Vincent"), ("WS", "Samoa", "Pacific/Apia"),
        ("SM", "San Marino", "Europe/San_Marino"), ("ST", "Sao Tome and Principe", "Africa/Sao_Tome"), ("SA", "Saudi Arabia", "Asia/Riyadh"),
        ("SN", "Senegal", "Africa/Dakar"), ("RS", "Serbia", "Europe/Belgrade"), ("SC", "Seychelles", "Indian/Mahe"),
        ("SL", "Sierra Leone", "Africa/Freetown"), ("SG", "Singapore", "Asia/Singapore"), ("SK", "Slovakia", "Europe/Bratislava"),
        ("SI", "Slovenia", "Europe/Ljubljana"), ("SB", "Solomon Islands", "Pacific/Guadalcanal"), ("SO", "Somalia", "Africa/Mogadishu"),
        ("ZA", "South Africa", "Africa/Johannesburg"), ("SS", "South Sudan", "Africa/Juba"), ("ES", "Spain", "Europe/Madrid"),
        ("LK", "Sri Lanka", "Asia/Colombo"), ("SD", "Sudan", "Africa/Khartoum"), ("SR", "Suriname", "America/Paramaribo"),
        ("SE", "Sweden", "Europe/Stockholm"), ("CH", "Switzerland", "Europe/Zurich"), ("SY", "Syria", "Asia/Damascus"),
        ("TW", "Taiwan", "Asia/Taipei"), ("TJ", "Tajikistan", "Asia/Dushanbe"), ("TZ", "Tanzania", "Africa/Dar_es_Salaam"),
        ("TH", "Thailand", "Asia/Bangkok"), ("TL", "Timor-Leste", "Asia/Dili"), ("TG", "Togo", "Africa/Lome"),
        ("TO", "Tonga", "Pacific/Tongatapu"), ("TT", "Trinidad and Tobago", "America/Port_of_Spain"), ("TN", "Tunisia", "Africa/Tunis"),
        ("TR", "Turkey", "Europe/Istanbul"), ("TM", "Turkmenistan", "Asia/Ashgabat"), ("TV", "Tuvalu", "Pacific/Funafuti"),
        ("UG", "Uganda", "Africa/Kampala"), ("UA", "Ukraine", "Europe/Kyiv"), ("AE", "United Arab Emirates", "Asia/Dubai"),
        ("GB", "United Kingdom", "Europe/London"), ("US", "United States", "America/New_York"), ("UY", "Uruguay", "America/Montevideo"),
        ("UZ", "Uzbekistan", "Asia/Tashkent"), ("VU", "Vanuatu", "Pacific/Efate"), ("VA", "Vatican City", "Europe/Vatican"),
        ("VE", "Venezuela", "America/Caracas"), ("VN", "Vietnam", "Asia/Ho_Chi_Minh"), ("YE", "Yemen", "Asia/Aden"),
        ("ZM", "Zambia", "Africa/Lusaka"), ("ZW", "Zimbabwe", "Africa/Harare"),
    ];

    private static readonly Dictionary<string, string> ByName = BuildNames();
    private static readonly Dictionary<string, string> ByCode =
        All.ToDictionary(c => c.Code, c => c.Timezone, StringComparer.OrdinalIgnoreCase);

    private static Dictionary<string, string> BuildNames()
    {
        var d = All.ToDictionary(c => c.Name, c => c.Timezone, StringComparer.OrdinalIgnoreCase);
        // Common alternative spellings of the same countries.
        d["UAE"] = "Asia/Dubai"; d["USA"] = "America/New_York"; d["United States of America"] = "America/New_York";
        d["UK"] = "Europe/London"; d["Great Britain"] = "Europe/London"; d["England"] = "Europe/London";
        d["Korea, South"] = "Asia/Seoul"; d["Republic of Korea"] = "Asia/Seoul"; d["Czechia"] = "Europe/Prague";
        d["Turkiye"] = "Europe/Istanbul"; d["Ivory Coast"] = "Africa/Abidjan"; d["Burma"] = "Asia/Yangon";
        d["Swaziland"] = "Africa/Mbabane"; d["Macedonia"] = "Europe/Skopje"; d["Cabo Verde"] = "Atlantic/Cape_Verde";
        d["East Timor"] = "Asia/Dili"; d["Russian Federation"] = "Europe/Moscow"; d["Viet Nam"] = "Asia/Ho_Chi_Minh";
        return d;
    }

    /// <summary>The default zone for a country, matched by its code first, then by name; null when unknown.</summary>
    internal static string? For(string? code, string? name)
    {
        if (!string.IsNullOrWhiteSpace(code) && ByCode.TryGetValue(code.Trim(), out var byCode)) return byCode;
        if (!string.IsNullOrWhiteSpace(name) && ByName.TryGetValue(name.Trim(), out var byName)) return byName;
        return null;
    }
}
