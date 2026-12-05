namespace NevApps.Classes;

public static class Constants
{
    // Toggle via configuration ReleaseAdmin, or: dotnet build -p:AdminBuild=true
#if ADMIN
    public const bool IsAdmin = true;
#else
    public const bool IsAdmin = false;
#endif

    public const int MaxBackups = 5;
    public const string DbName = "NevDB.db3",
        BackupFolderName = "backups",
        APIUrl = "https://nevapi.azurewebsites.net",
        APIKey = "",
        OnLoadErrorMessage =
        "Error while loading the contents. If this persists, kindly contact Support.",
        EntryAddedMessage = "Entry added successfully!",
        EntryDeletedMessage = "Entry deleted successfully!",
        RequiredFieldsMessage = "Please fill in all required fields correctly.",
        InvalidDateMessage = "The date is not valid. Correct it before saving.",
        ScannedTextCopiedMessage = "Scanned text copied.",
        CopiedToClipboardMessage = "Copied to clipboard",
        ReplySentMessage = "Reply sent successfully",
        NoEntriesMessage = "No entries yet!";


    // Calendar greetings and shared observance messages.
    public const string ObservancesTitle = "Zoroastrian Observances";
    public const string ObservancesListTitle = "Zoroastrian observances";
    public const string AddObservancesTitle = "Add Observances";
    public const string ObservancesIntroductionMessage = "View Gahambars, important dates, and fire temple consecration anniversaries. You can review the list and add to your reminders.";
    public const string SaveObservancesMessage = "Do you want to save all these entries to your Reminders?";
    public const string LoadingObservancesMessage = "Loading observances…";
    public const string ObservancesLoadErrorMessage = "Unable to load observances. Please check your connection and try again.";
    public const string NoObservancesMessage = "No observances are available.";
    public const string ObservancesSaveErrorMessage = "Unable to save the observances. Please try again.";
    public const string ObservancesChoiceSaveErrorMessage = "Unable to save your choice. Please try again.";
    public const string DeclineObservancesTitle = "Stop reminder offers?";
    public const string DeclineObservancesMessage = "Continuing will permanently stop this automatic message and its reminder-list download.";
    public const string KhordadSalGreetingTitle = "Khordad Sal Mubarak! 🌸";
    public const string KhordadSalGreetingMessage = "Wishing you and your loved ones blessings on the birth anniversary of Prophet Zarathushtra.";
    public const string DisoMessageTitle = "Zarthosht No Diso";
    public const string DisoMessage = "Today we commemorate the passing of Prophet Zarathushtra—a time for remembrance, prayer, and reflection on Good Thoughts, Good Words, and Good Deeds.";
    public const string ObservancesSavedMessageFormat = "{0} reminders added.";
    public const string NavrozGreetingMessage = @"✨ <b>Navroz Mubarak to you and your loved ones!</b> 🌸<br /><br />
        Have a blessed and prosperous year ahead. 🌟<br /><br />
        If you enjoy this app & find the calendar helpful, then please share it with our Zoroastrian Community and help expand the reach! 💖<br /><br />
        More new features will be added over time. 🚀";
    public const string NavrozGreetingTitle = "Navroz Mubarak! 🌞";

    /// <summary>Distance and repetition thresholds for the optional saved-route detail choice.</summary>
    public static class RouteCapture
    {
        public const double RepeatedPlaceTriggerMeters = 100;
        public const double DetailedSpacingMeters = 20;
        public const double CompactSpacingMeters = 100;
        public const int MinimumRepeatedLookups = 3;
    }

    public const string RouteDetailTitle = "Your Route";
    public const string RouteDetailMessage = "Choose route detail to save";
    public const string RouteDetailSizeMessage = "Your distance and stops stay unchanged.";
    public const string RouteDetailDetailedMessage = "Keeps more bends and turns (trail).";
    public const string RouteDetailCompactMessage = "Some bends may look straighter (city).";

    public static readonly string[] EvIndicators = new[]
    {
        "elec", // general EV hint ("electric", "ev")

        // Ford
        "mach-e",
        "mustang mach-e",
        "light",

        // Tesla
        "tesla",
        "cybertruck",

        // Nissan
        "leaf",
        "ariya",

        // Chevrolet
        "bolt",

        // Volkswagen ID series
        "id",

        // Hyundai
        "ioniq",

        // Kia
        "ev",

        // BMW i-series
        "i3", "i4", "i5",
        "i7", "ix", "ix3",

        // Mercedes EQ series
        "eq",

        // Audi
        "e-tron",

        // Porsche
        "taycan",

        // Volvo / Polestar
        "recharge",
        "polestar",

        // Lucid
        "lucid",

        // Rivian
        "r1t", "r1s",
        "r2", "r3",

        // Jaguar
        "i-pace",

        // Mazda
        "mx-30",

        // Subaru
        "solterra",

        // Toyota
        "bz4x",

        // Honda
        "prologue",
        "honda e",
        "e:ny1",

        // Other EV brands
        "fisker",
        "vinfast",
        "atto",
        "byd",
        "smart",

        // Zero Motorcycles (USA)
        "zero s", "zero sr",
        "zero ds", "zero sr/f",
        "zero sr/s",

        // LiveWire (Harley-Davidson EV brand)
        "livewire",
        "livewire one",
        "s2 del mar",

        // Energica (Italy)
        "energica",
        "ego", "eva ribelle", "esseesse9",

        // SONDORS Metacycle
        "metacycle",

        // BMW Electric Motorcycle
        "ce 04", "ce 02",

        // Honda Electric Bikes
        "em1 e:",

        // Yamaha Electric
        "e01", "ne01", "neox",

        // KTM Electric
        "freeride e",

        // Ducati Electric (V21L MotoE)
        "v21l"
    };

    public static class AutoPay
    {
        public const string Daily = "D",
            Weekly = "W",
            BiWeekly = "B",
            Monthly = "M",
            Quarterly = "Q",
            HalfYearly = "H",
            Yearly = "Y";

        public static readonly Dictionary<string, string> Frequencies = new()
        {
            { Daily, "Daily" },
            { Weekly, "Weekly" },
            { BiWeekly, "Bi-weekly" },
            { Monthly, "Monthly" },
            { Quarterly, "Quarterly" },
            { HalfYearly, "Half-yearly" },
            { Yearly, "Yearly" }
        };
    }

    public static class Conversions
    {
        public const decimal KmToMiles = 0.621371m,
            MilesToKm = 1 / KmToMiles,
            LitresToUsGallons = 0.264172m,
            UsGallonsToLitres = 1 / LitresToUsGallons;
    }

    public static class Categories
    {
        public const string Bank = "Bank",
            Car = "Car",
            Food = "Food",
            Medical = "Medical",
            Payment = "Payment",
            Shopping = "Shopping",
            Travel = "Travel";

        public static readonly List<string> AllCategories = new()
        {
            Bank, Car, Food, Medical, Payment, Shopping, Travel
        };
    }
}
