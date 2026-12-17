using System;
using System.Collections.Generic;

namespace csrev;

public class StationPoint
{
    public string Name {get; set;} = "";
    public string Prefecture {get; set;} = "";
    public double Latitude {get; set;}
    public double Longitude {get; set;}
    public string Shindo {get; set;} = "0";
    public string RawHex { get; set; } = "#2563EB";
}

public class EarthquakeEvent
{
    public string Id {get; set;} = "";
    public string Hypocenter {get; set;} = "Ishikawa Prefecture";
    public double Latitude {get; set;} = 37.5;
    public double Longitude {get; set;} = 137.2;
    public double Magnitude {get; set;} = 3.7;
    public string Depth {get; set;} = "10km";
    public string MaxShindo {get; set;} = "2"; // "0", "1", "2", "3", "4", "5-", "5+", "6-", "6+", "7"
    public string TsunamiLevel {get; set;} = "none"; // "none", "fct", "adv", "wrn", "mwrn"
    public DateTime Time {get; set;} = DateTime.Now;
    public bool IsWarning {get; set;} = false;
    public bool IsActiveEew {get; set;} = false;
    public int ReportNumber {get; set;} = 1;
    public List<StationPoint> Stations {get; set;} = new();
    public string IssueType {get; set;} = "DetailScale";
}
