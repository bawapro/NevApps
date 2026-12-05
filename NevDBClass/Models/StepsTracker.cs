using System.ComponentModel.DataAnnotations.Schema;

namespace NevDBClass.Models;

public class StepsTracker
{
    public int Id { get; set; }

    public DateTime StartDateTime { get; set; }

    public DateTime EndDateTime { get; set; }

    [Column(TypeName = "TEXT COLLATE NOCASE")]
    public string Start { get; set; } = "";

    [Column(TypeName = "TEXT COLLATE NOCASE")]
    public string End { get; set; } = "";

    public int Steps { get; set; }

    public decimal Distance { get; set; }

    [Column(TypeName = "TEXT COLLATE NOCASE")]
    public string Mode { get; set; } = "Walk";

    public string RawData { get; set; } = "";
}