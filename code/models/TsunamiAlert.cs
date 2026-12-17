using System;
using System.Collections.Generic;
using System.Linq;

namespace csrev;

public class TsunamiAlert
{
    public string Id { get; set; } = "";
    public DateTime IssuedAt { get; set; }
    public bool Cancelled { get; set; }
    public List<TsunamiArea> Areas { get; set; } = new();

    public bool HasThreat => !Cancelled && Areas.Count > 0;

    public string Level
    {
        get
        {
            if (Cancelled)
                return "none";

            string? grade = Areas
                .OrderByDescending(area => area.Grade switch
                {
                    "MajorWarning" => 4,
                    "Warning" => 3,
                    "Watch" => 2,
                    "Unknown" => 1,
                    _ => 0
                })
                .Select(area => area.Grade)
                .FirstOrDefault();

            return grade switch
            {
                "MajorWarning" => "mwrn",
                "Warning" => "wrn",
                "Watch" => "adv",
                "Unknown" => "fct",
                _ => "none"
            };
        }
    }

    public string Signature => $"{Id}|{Cancelled}|{string.Join(",", Areas.Select(a => $"{a.Name}:{a.Grade}:{a.Immediate}"))}";
}

public class TsunamiArea
{
    public string Name { get; set; } = "";
    public string Grade { get; set; } = "";
    public bool Immediate { get; set; }
}
