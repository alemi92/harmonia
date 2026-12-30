using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Harmonia.Canvas;
using Scada;
using Scada.Data.Adapters;
using Scada.Data.Const;
using Scada.Data.Entities;
using Scada.Data.Models;
using Scada.Data.Tables;

namespace Harmonia.Project;

/// <summary>How a diagram is put to work.</summary>
public record SiteOptions
{
    /// <summary>Where the controller is. For a practice plant it's this computer.</summary>
    public string ControllerHost { get; init; } = "127.0.0.1";
    public int ControllerPort { get; init; } = 502;
    /// <summary>A pretend plant. Machines may then be switched at once, faults can be tried, and time may run faster.</summary>
    public bool Practice { get; init; }
    public double Speed { get; init; } = 1;
    /// <summary>The hour at which a practice plant starts.</summary>
    public double StartHour { get; init; } = 9;
    public int ServerPort { get; init; } = 10000;
}

/// <summary>The names and passwords of one site. They're made at random the first time and kept in the site's folder, readable by its owner only.</summary>
public record SiteKeys(string SecretKey, string CommPassword, string AppPassword, string RulesPassword, string AdminPassword, string OperatorPassword, string ViewerPassword)
{
    public const string CommUser = "ScadaComm", AppUser = "HarmoniaApp", RulesUser = "HarmoniaRules", Admin = "admin", Operator = "operator", Viewer = "viewer";
    // No letters that look alike, because people type these.
    static string Word(int n) => RandomNumberGenerator.GetString("abcdefghjkmnpqrstuvwxyzACDEFGHJKLMNPQRTUVWXY34679", n);
    public static SiteKeys Fresh() => new(Convert.ToHexString(RandomNumberGenerator.GetBytes(32)), Word(24), Word(24), Word(24), Word(10), Word(10), Word(10));
}

/// <summary>Writes everything that Rapid SCADA needs to run a diagram: the channels with their names, units, limits and archives, the users and their rights, the line to the controller, and the rules.
/// Nobody types a channel number.</summary>
public static class Site
{
    public const int CommUserId = 1, AppUserId = 2, RulesUserId = 3, AdminId = 11, OperatorId = 12, ViewerId = 13, OperatorRole = 101, PlantObj = 1, SystemObj = 2, Device = 1, Line = 1;
    public const string DiagramPath = "Harmonia/site.json"; const int CurMin = 0b11, CurMinHour = 0b111, Cur = 0b1;

    static Stream Resource(string name) => Assembly.GetExecutingAssembly().GetManifestResourceStream(name) ?? throw new FileNotFoundException(name);
    /// <summary>The text of the diagram as it goes to work, with a number for every channel.</summary>
    public static string Ready(Diagram doc, Catalog cat) { doc.Points.Build(doc, cat); return doc.Write(); }
    public static string HashOf(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    public static ConfigDataset Tables(Diagram doc, Catalog cat, SiteKeys keys)
    {
        var d = new ConfigDataset(); foreach (var t in d.AllTables) if (t.Name is "Archive" or "ArchiveKind" or "CnlStatus" or "CnlType" or "DataType" or "DevType" or "Format" or "Quantity" or "Role" or "Unit" or "ViewType") Load(t);
        d.ObjTable.AddItem(new Obj { ObjNum = PlantObj, Name = Text(doc.Name, 100), Code = "Plant" }); d.ObjTable.AddItem(new Obj { ObjNum = SystemObj, Name = "The system itself", Code = "System" });
        d.CommLineTable.AddItem(new CommLine { CommLineNum = Line, Name = "Site controller" }); d.DeviceTable.AddItem(new Device { DeviceNum = Device, Name = "Site controller", Code = "Controller", DevTypeID = d.DevTypeTable.First(t => t.Driver == "DrvModbus").DevTypeID, NumAddress = 1, CommLineNum = Line });
        d.RoleTable.RemoveItem(OperatorRole); d.RoleTable.AddItem(new Role { RoleID = OperatorRole, Name = "Operator", Code = "HarmoniaOperator", Descr = "Runs the plant, but doesn't change whether the rules may switch it" });
        d.ObjRightTable.AddItem(new ObjRight { ObjRightID = 1, ObjNum = PlantObj, RoleID = OperatorRole, View = true, Control = true }); d.ObjRightTable.AddItem(new ObjRight { ObjRightID = 2, ObjNum = SystemObj, RoleID = OperatorRole, View = true });
        void User(int id, string name, string password, int role, string about) => d.UserTable.AddItem(new User { UserID = id, Enabled = true, Name = name, Password = ScadaUtils.GetPasswordHash(id, password), RoleID = role, Descr = about });
        User(CommUserId, SiteKeys.CommUser, keys.CommPassword, RoleID.Application, "The link with the controller"); User(AppUserId, SiteKeys.AppUser, keys.AppPassword, RoleID.Application, "The Harmonia window. People sign in to it with their own names"); User(RulesUserId, SiteKeys.RulesUser, keys.RulesPassword, RoleID.Application, "Gives the orders of the rules");
        User(AdminId, SiteKeys.Admin, keys.AdminPassword, RoleID.Administrator, "May do everything"); User(OperatorId, SiteKeys.Operator, keys.OperatorPassword, OperatorRole, "Runs the plant"); User(ViewerId, SiteKeys.Viewer, keys.ViewerPassword, RoleID.Guest, "Only looks");
        d.ViewTable.AddItem(new View { ViewID = 1, Path = DiagramPath, Title = Text(doc.Name, 100), ObjNum = PlantObj, Hidden = true }); d.ViewTable.AddItem(new View { ViewID = 2, Path = "Harmonia/Plant.tbl", Title = Text(doc.Name, 100), ObjNum = PlantObj });

        var points = doc.Points.Build(doc, cat); var flat = new Flat(doc, cat.With(doc)); var lim = 0;
        int? Unit(string name)
        {
            if (name == "") return null; if (d.UnitTable.FirstOrDefault(u => u.Code == name || u.Name == name) is { } u) return u.UnitID;
            var id = Math.Max(200, d.UnitTable.Max(q => q.UnitID) + 1); d.UnitTable.AddItem(new Unit { UnitID = id, Name = Text(name, 50), Code = Text(name, 50) }); return id;
        }
        int? Format(Signal p) => p.Use == PointUse.Alarm ? null : d.FormatTable.FirstOrDefault(f => f.Code == (p.OnOff ? "OffOn" : "N" + (int)Math.Clamp(p.Digits, 0, 4)))?.FormatID;
        // The levels that the diagram knows for a sensor become its limits in Rapid SCADA, so that its web pages colour the same readings.
        int? Limits(Signal p)
        {
            if (p.Use != PointUse.Sensor || flat.Order.Find(n => n.Kind == "reading" && (int)n.Num("channel") == p.Channel) is not { } n) return null; double? Opt(string s) => s.Trim() == "" ? null : Diagram.Num(s);
            var band = flat.Order.Find(r => r.Kind == "range" && flat.Feeds[r.Id][0] is { Port: 0 } e && e.Node == n.Id); var l = new Lim { LimID = lim + 1, Name = Text(p.Name, 100), LoLo = Opt(n["least"]), HiHi = Opt(n["most"]), Low = band == null ? null : band.Num("lo"), High = band == null ? null : band.Num("hi") };
            if (l.LoLo == null && l.HiHi == null && l.Low == null) return null; d.LimTable.AddItem(l); return ++lim;
        }
        foreach (var p in points)
        {
            var tag = TagOf(p); d.CnlTable.AddItem(new Cnl
            {
                CnlNum = p.Channel, Active = true, Name = Text(p.Name, 100), Code = p.Key, CnlTypeID = p.Orders ? CnlTypeID.InputOutput : CnlTypeID.Input, ObjNum = p.Use == PointUse.System ? SystemObj : PlantObj,
                DeviceNum = tag == null ? null : Device, TagCode = tag ?? "", FormatID = Format(p), UnitID = p.OnOff ? null : Unit(p.Unit), LimID = Limits(p), EventMask = p.Use == PointUse.Machine ? 1 << EventBit.Enabled | 1 << EventBit.Command : 0,
                ArchiveMask = p.Use switch { PointUse.Sensor or PointUse.Machine or PointUse.Output => CurMinHour, PointUse.Alarm or PointUse.Held => CurMin, PointUse.System when p.Key == PointMap.Sys.Beat => CurMin, _ => Cur }
            });
        }
        return d;
    }
    static string Text(string s, int n) => s.Length > n ? s[..n] : s;
    /// <summary>The name of a point in the controller, or null when it isn't in the controller.</summary>
    static string? TagOf(Signal p) => p.Slot >= 0 ? "c" + p.Channel : p.Key switch { PointMap.Sys.Order => "beat", PointMap.Sys.Fault => "fault", PointMap.Sys.Safe => "safe", PointMap.Sys.ControllerClock => "clock", _ => null };
    static void Load(IBaseTable table) { var file = Path.GetTempFileName(); try { using (var r = Resource("base/" + table.Name + ".xml")) using (var f = File.Create(file)) r.CopyTo(f); table.Load(file); } finally { File.Delete(file); } }

    /// <summary>What to read from the controller and what to write, in the form of Rapid SCADA's Modbus driver.</summary>
    static XElement Template(IReadOnlyList<Signal> points, bool practice)
    {
        static XElement Elem(string tag, string name, string type, bool write) => new("Elem", new XAttribute("type", type), new XAttribute("byteOrder", ""), new XAttribute("readOnly", write ? "false" : "true"), new XAttribute("isBitMask", "false"), new XAttribute("tagCode", tag), new XAttribute("name", name));
        static XElement Group(string block, int address, string name, IEnumerable<XElement> elems) => new("ElemGroup", new XAttribute("active", "true"), new XAttribute("dataBlock", block), new XAttribute("address", address), new XAttribute("name", name), elems);
        IEnumerable<List<Signal>> Runs(PointUse use, int most)
        {
            List<Signal>? run = null; foreach (var p in points.Where(p => p.Use == use).OrderBy(p => p.Slot)) { if (run != null && (run[^1].Slot + 1 != p.Slot || run.Count == most)) { yield return run; run = null; } (run ??= []).Add(p); } if (run != null) yield return run;
        }
        return new("DeviceTemplate", new XElement("Options", new XElement("ZeroAddr", "true"), new XElement("DecAddr", "true"), new XElement("DefByteOrder2"), new XElement("DefByteOrder4"), new XElement("DefByteOrder8")),
            new XElement("ElemGroups", Group("InputRegisters", Registers.Clock, "Controller", [Elem("clock", "Clock", "uint", false), Elem("safe", "In its safe state", "ushort", false)]),
                Group("HoldingRegisters", Registers.Beat, "Heartbeat", practice ? [Elem("beat", "Heartbeat", "ushort", true), Elem("fault", "Fault to practise on", "ushort", true)] : [Elem("beat", "Heartbeat", "ushort", true)]),
                Runs(PointUse.Sensor, 50).Select(r => Group("InputRegisters", Registers.ReadingAt(r[0].Slot), "Readings from " + r[0].Channel, r.Select(p => Elem("c" + p.Channel, p.Name, "float", false)))), Runs(PointUse.Machine, 200).Select(r => Group("Coils", r[0].Slot, "Machines from " + r[0].Channel, r.Select(p => Elem("c" + p.Channel, p.Name, "bool", true))))),
            new XElement("Cmds"));
    }

    static XElement ServerConfig(SiteOptions o, SiteKeys keys)
    {
        XElement Archive(string code, string name, string kind, params (string, string)[] more) => new("Archive", new XAttribute("active", "true"), new XAttribute("code", code), new XAttribute("name", name), new XAttribute("kind", kind), new XAttribute("module", "ModArcBasic"), more.Concat([("LogEnabled", "false"), ("ReadOnly", "false"), ("UseCopyDir", "false")]).Select(q => new XElement("Option", new XAttribute("name", q.Item1), new XAttribute("value", q.Item2))));
        (string, string)[] Every(string unit) => [("IsPeriodic", "true"), ("MaxQueueSize", "1000"), ("PullToPeriod", "0"), ("Retention", unit == "Minute" ? "365" : "3650"), ("WriteWithPeriod", "true"), ("WritingPeriod", "1"), ("WritingPeriodUnit", unit)];
        return new("ScadaServerConfig",
            // A value that nobody renewed for 15 seconds turns Unreliable, and values from before a restart are marked Archival. The rules trust neither.
            new XElement("GeneralOptions", new XElement("UnrelIfInactive", 15), new XElement("MaxCurDataAge", 0), new XElement("UseArchivalStatus", "true"), new XElement("GenerateAckCmd", "false"), new XElement("DisableFormulas", "true"), new XElement("EnableFormulasObjNums"), new XElement("StopWait", 10), new XElement("MaxLogSize", 5)),
            new XElement("ListenerOptions", new XElement("Port", o.ServerPort), new XElement("Timeout", 10000), new XElement("SecretKey", keys.SecretKey)), new XElement("Modules", new XElement("Module", new XAttribute("code", "ModArcBasic")), new XElement("Module", new XAttribute("code", "ModHarmonia"))),
            new XElement("Archives", Archive("Cur", "Current data", "Current", ("FlushPeriod", "10")), Archive("Min", "Minute archive", "Historical", Every("Minute")), Archive("Hour", "Hourly archive", "Historical", Every("Hour")), Archive("Events", "Event archive", "Events", ("MaxQueueSize", "1000"), ("Retention", "3650"))));
    }
    static XElement Connection(string name, SiteOptions o, SiteKeys keys, string user, string password, string host = "localhost") => new(name, new XElement("Name", "Harmonia"), new XElement("Host", host), new XElement("Port", o.ServerPort), new XElement("Username", user), new XElement("Password", ScadaUtils.Encrypt(password)), new XElement("Timeout", 10000), new XElement("SecretKey", keys.SecretKey));
    static XElement CommConfig(SiteOptions o, SiteKeys keys)
    {
        IEnumerable<XElement> Options(params (string, string)[] all) => all.Select(q => new XElement("Option", new XAttribute("name", q.Item1), new XAttribute("value", q.Item2)));
        return new("ScadaCommConfig",
            // Every reading is sent at every turn, changed or not. That's how the server can tell a steady reading from a dead line.
            new XElement("GeneralOptions", new XElement("IsBound", "true"), new XElement("SendModifiedData", "false"), new XElement("SendAllDataPeriod", 0), new XElement("EnableCommands", "true"), new XElement("EnableFileCommands", "false"), new XElement("StartLinesOnCommand", "false"), new XElement("StopWait", 10), new XElement("MaxLogSize", 5)),
            Connection("ConnectionOptions", o, keys, SiteKeys.CommUser, keys.CommPassword),
            new XElement("DataSources", new XElement("DataSource", new XAttribute("active", "true"), new XAttribute("code", "ScadaServer"), new XAttribute("name", "Server"), new XAttribute("driver", "DrvDsScadaServer"), Options(("ClientLogEnabled", "false"), ("Connection", ""), ("DataLifetime", "10"), ("DeviceFilter", ""), ("MaxQueueSize", "1000"), ("ReadConfigDb", "true"), ("UseDefaultConn", "true")))),
            new XElement("Lines", new XElement("Line", new XAttribute("active", "true"), new XAttribute("isBound", "true"), new XAttribute("number", Line), new XAttribute("name", "Site controller"),
                new XElement("LineOptions", new XElement("ReqRetries", 2), new XElement("CycleDelay", 0), new XElement("CmdEnabled", "true"), new XElement("PollAfterCmd", "true"), new XElement("DetailedLog", "false")),
                new XElement("Channel", new XAttribute("type", "TcpClient"), new XAttribute("driver", "DrvCnlBasic"), Options(("Host", o.ControllerHost), ("TcpPort", o.ControllerPort.ToString()), ("ReconnectAfter", "2"), ("StayConnected", "true"), ("DisconnectOnError", "true"), ("Behavior", "Master"), ("ConnectionMode", "Individual"))),
                new XElement("CustomOptions", Options(("TransMode", "TCP"))),
                new XElement("DevicePolling", new XElement("Device", new XAttribute("active", "true"), new XAttribute("isBound", "true"), new XAttribute("number", Device), new XAttribute("name", "Site controller"), new XAttribute("driver", "DrvModbus"), new XAttribute("numAddress", 1), new XAttribute("strAddress", ""), new XAttribute("pollOnCmd", "false"), new XAttribute("timeout", 1500), new XAttribute("delay", 300), new XAttribute("time", "00:00:00"), new XAttribute("period", "00:00:00"), new XAttribute("cmdLine", "Harmonia_Controller.xml"))))));
    }
    static XElement RulesConfig(SiteOptions o, string hash) => new("ModHarmonia", new XElement("Diagram", DiagramPath), new XElement("Hash", hash), new XElement("User", RulesUserId), new XElement("Practice", o.Practice ? "true" : "false"),
        new XElement("Speed", o.Speed.ToString(System.Globalization.CultureInfo.InvariantCulture)), new XElement("Clock", (o.StartHour * 3600).ToString(System.Globalization.CultureInfo.InvariantCulture)), new XElement("Live", o.Practice ? "true" : "false"));
    static XElement TableView(IEnumerable<Signal> points) => new("TableView", new XElement("TableOptions", new XElement("UseDefault", "true")), new XElement("TableItems", points.Where(p => p.Use is PointUse.Sensor or PointUse.Machine or PointUse.Output or PointUse.Held).Select(p => new XElement("Item", new XAttribute("cnlNum", p.Channel), new XAttribute("autoText", "true")))));

    // A file appears whole or not at all.
    static void Put(string file, string text, bool secret = false)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!); var fresh = file + ".new"; File.Delete(fresh);
        var how = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write }; if (secret && !OperatingSystem.IsWindows()) how.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        using (var f = new FileStream(fresh, how)) { f.Write(Encoding.UTF8.GetBytes(text)); f.Flush(true); } File.Move(fresh, file, true);
    }
    static string Xml(XElement e) => "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" + e + "\n";

    /// <summary>Writes a project that Rapid SCADA's Administrator can open, for a server that isn't this computer.</summary>
    public static void WriteProject(string folder, Diagram doc, Catalog cat, SiteOptions o, SiteKeys keys)
    {
        var name = Text(string.Concat(doc.Name.Select(c => char.IsAsciiLetterOrDigit(c) ? c : '_')).Trim('_') is { Length: > 0 } n ? n : "Harmonia", 40); var text = Ready(doc, cat); var points = doc.Points.Build(doc, cat); var tables = Tables(doc, cat, keys);
        var run = Path.Combine(folder, "Instances", "Default"); Directory.CreateDirectory(Path.Combine(folder, "BaseXML")); foreach (var t in tables.AllTables) t.Save(Path.Combine(folder, "BaseXML", t.Name + ".xml"));
        Put(Path.Combine(folder, name + ".rsproj"), Xml(new("ScadaProject", new XElement("AdminVersion", "6.0.0.0"), new XElement("ProjectVersion", "1.0"), new XElement("Description", "Made by Harmonia from the diagram " + doc.Name), new XElement("Instances", new XElement("Instance", new XElement("ID", 1), new XElement("Name", "Default"), new XElement("ServerApp", new XAttribute("enabled", "true")), new XElement("CommApp", new XAttribute("enabled", "true")), new XElement("WebApp", new XAttribute("enabled", "false")), new XElement("DeploymentProfile"))))));
        Put(Path.Combine(folder, "Deployment.xml"), Xml(new("DeploymentConfig"))); Put(Path.Combine(folder, "Views", "Harmonia", "site.json"), text); Put(Path.Combine(folder, "Views", "Harmonia", "Plant.tbl"), Xml(TableView(points)));
        Configs(Path.Combine(run, "ScadaServer", "Config"), Path.Combine(run, "ScadaComm", "Config"), points, o, keys, HashOf(text)); Put(Path.Combine(folder, "Controller.md"), Registers.Sheet(doc, points));
    }
    static void Configs(string server, string comm, IReadOnlyList<Signal> points, SiteOptions o, SiteKeys keys, string hash)
    {
        Put(Path.Combine(server, "ScadaServerConfig.xml"), Xml(ServerConfig(o, keys)), true); Put(Path.Combine(server, "ModHarmonia.xml"), Xml(RulesConfig(o, hash))); Put(Path.Combine(server, "ModArcBasic.xml"), Xml(new("ModArcBasic", new XElement("UseDefaultDir", "true"), new XElement("ArcDir"), new XElement("ArcCopyDir"))));
        Put(Path.Combine(comm, "ScadaCommConfig.xml"), Xml(CommConfig(o, keys)), true); Put(Path.Combine(comm, "Harmonia_Controller.xml"), Xml(Template(points, o.Practice)));
    }

    /// <summary>The keys of a site, made at its first start.</summary>
    public static SiteKeys Keys(string folder)
    {
        var file = Path.Combine(folder, "keys.json"); if (File.Exists(file)) return JsonSerializer.Deserialize<SiteKeys>(File.ReadAllText(file)) ?? throw new InvalidDataException("keys.json is empty.");
        var keys = SiteKeys.Fresh(); Put(file, JsonSerializer.Serialize(keys, new JsonSerializerOptions { WriteIndented = true }), true); return keys;
    }

    /// <summary>Puts a diagram to work in a folder: Rapid SCADA's programs from "parts", its configuration, and the project. History, passwords and what the rules remember stay as they were.
    /// It refuses a diagram that could be unsafe.</summary>
    /// <returns>Findings that a person should know. The diagram given is changed: every part now has its channel number.</returns>
    public static List<Finding> Deploy(string folder, string parts, Diagram doc, Catalog cat, SiteOptions o)
    {
        var found = Safety.Inspect(doc, cat); if (found.Exists(f => f.Refuse)) throw new UnsafeDiagramException(found.Where(f => f.Refuse).Select(f => f.Text).ToList());
        Directory.CreateDirectory(folder); var keys = Keys(folder); var text = Ready(doc, cat); var points = doc.Points.Build(doc, cat); var tables = Tables(doc, cat, keys);
        foreach (var app in new[] { "ScadaServer", "ScadaComm" })
        {
            foreach (var d in new[] { "Config", "Lang", "Log", "Storage", "Cmd", "Temp", app == "ScadaServer" ? "Mod" : "Drv" }) Directory.CreateDirectory(Path.Combine(folder, app, d));
            foreach (var f in Directory.GetFiles(parts, "*", SearchOption.AllDirectories)) { var rel = Path.GetRelativePath(parts, f); if (rel.StartsWith(app == "ScadaServer" ? "Drv" : "Mod")) continue; var to = Path.Combine(folder, app, rel); Directory.CreateDirectory(Path.GetDirectoryName(to)!); if (!Same(f, to)) File.Copy(f, to, true); }
            foreach (var lang in Assembly.GetExecutingAssembly().GetManifestResourceNames().Where(r => r.StartsWith("lang/"))) { using var r = new StreamReader(Resource(lang)); Put(Path.Combine(folder, app, "Lang", lang[5..]), r.ReadToEnd()); }
        }
        var dat = Path.Combine(folder, "BaseDAT"); Directory.CreateDirectory(dat); foreach (var t in tables.AllTables) new BaseTableAdapter { FileName = Path.Combine(dat, t.FileNameDat) }.Update(t);
        Put(Path.Combine(folder, "Config", "ScadaInstanceConfig.xml"), Xml(new("ScadaInstanceConfig", new XElement("Culture", "en-GB"), new XElement("LogDir"), new XElement("DefaultConnection"), new XElement("ActiveStorage", "FileStorage"), new XElement("Connections"), new XElement("Storages", new XElement("Storage", new XAttribute("code", "FileStorage"), new XElement("ViewAvailable", "true"))))));
        Put(Path.Combine(folder, "Views", "Harmonia", "site.json"), text); Put(Path.Combine(folder, "Views", "Harmonia", "Plant.tbl"), Xml(TableView(points))); Configs(Path.Combine(folder, "ScadaServer", "Config"), Path.Combine(folder, "ScadaComm", "Config"), points, o, keys, HashOf(text));
        Put(Path.Combine(folder, "app.xml"), Xml(Connection("ConnectionOptions", o, keys, SiteKeys.AppUser, keys.AppPassword)), true); WriteProject(Path.Combine(folder, "project"), doc, cat, o, keys);
        Put(Path.Combine(folder, "passwords.txt"), $"Sign in to the Harmonia window with one of these.\n\n{SiteKeys.Admin}: {keys.AdminPassword}   (may do everything)\n{SiteKeys.Operator}: {keys.OperatorPassword}   (runs the plant)\n{SiteKeys.Viewer}: {keys.ViewerPassword}   (only looks)\n", true);
        return found;
    }
    static bool Same(string a, string b) { var (x, y) = (new FileInfo(a), new FileInfo(b)); return y.Exists && x.Length == y.Length && x.LastWriteTimeUtc == y.LastWriteTimeUtc; }
}

public sealed class UnsafeDiagramException(IReadOnlyList<string> why) : Exception("This diagram can't be put to work yet:\n- " + string.Join("\n- ", why)) { public IReadOnlyList<string> Why => why; }
