using System.Xml;
using System.Xml.Linq;

namespace NullServers.Network;

internal sealed record SavedProp(BuildingObject State, Point3 Euler, Point3 Velocity, Point3 AngularVelocity)
{
    internal bool Valid => State?.Valid == true && State.Id is > 0 and < 1000000 &&
        Euler?.Valid(360f) == true && Velocity?.Valid() == true && AngularVelocity?.Valid() == true;
}

internal sealed record SavedBuilding(string Map, SavedProp[] Props)
{
    internal const int MaxBytes = 4 * 1024 * 1024;

    internal bool Valid
    {
        get
        {
            if (string.IsNullOrWhiteSpace(Map) || Map.Length > 256 ||
                Props is not { Length: > 0 and <= SandboxMessage.MaxObjectsPerPlayer } || Props.Any(prop => prop?.Valid != true))
            {
                return false;
            }

            var ids = new Dictionary<int, BuildingObject>();
            foreach (SavedProp prop in Props)
            {
                if (!ids.TryAdd(prop.State.Id, prop.State))
                {
                    return false;
                }
            }

            return ids.Values.All(state => (state.Weld == 0 || ids.ContainsKey(state.Weld)) &&
                (state.Media is not { Source: > 0 } media ||
                    MediaSettings.Kind(state.Asset) == MediaDevice.Monitor &&
                    MediaSettings.Kind(ids.GetValueOrDefault(media.Source)?.Asset) == MediaDevice.Camera));
        }
    }

    internal void Write(Stream stream)
    {
        if (!Valid)
        {
            throw new InvalidDataException("The building contains invalid prop data.");
        }

        new XDocument(new XElement("Building", new XAttribute("Version", 1), new XAttribute("Map", Map),
            Props.Select(WriteProp))).Save(stream);
    }

    internal static SavedBuilding Read(Stream stream)
    {
        if (stream.Length > MaxBytes)
        {
            throw new InvalidDataException("Building files can be up to 4 MB.");
        }

        using XmlReader reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaxBytes
        });
        XElement root = XDocument.Load(reader).Root;
        if (root?.Name != "Building" || (int?)root.Attribute("Version") != 1)
        {
            throw new InvalidDataException("Expected a version 1 Building XML file.");
        }

        var props = root.Elements().Take(SandboxMessage.MaxObjectsPerPlayer + 1).ToArray();
        if (props.Length > SandboxMessage.MaxObjectsPerPlayer || props.Any(element => element.Name != "Prop"))
        {
            throw new InvalidDataException("Invalid prop list or too many props.");
        }

        SavedBuilding building = new((string)root.Attribute("Map"), props.Select(ReadProp).ToArray());
        if (!building.Valid)
        {
            throw new InvalidDataException("Invalid building map, prop settings or links.");
        }

        return building;
    }

    private static XElement WriteProp(SavedProp prop)
    {
        BuildingObject state = prop.State;
        return new XElement("Prop", new XAttribute("Id", state.Id), new XAttribute("Asset", state.Asset),
            Vector("P", state.Position), Vector("R", prop.Euler), Vector("V", prop.Velocity),
            Vector("A", prop.AngularVelocity), Vector("S", state.Scale),
            new XAttribute("Mass", state.Mass), new XAttribute("Gravity", state.Gravity ?? state.Dynamic),
            new XAttribute("Kinematic", !state.Dynamic), new XAttribute("Color", state.Color),
            new XAttribute("Texture", state.Texture ?? ""), new XAttribute("Effects", state.Effects),
            new XAttribute("Weld", state.Weld), new XAttribute("Solid", state.Solid), new XAttribute(
                "Hidden",
                state.Hidden),
            new XAttribute("Decoration", state.Decoration), new XAttribute("Opacity", state.Opacity),
            state.Light is { } light ? new XElement("Light", new XAttribute("Mode", light.Mode),
                new XAttribute("Color", light.Color), new XAttribute("Intensity", light.Intensity),
                new XAttribute("Range", light.Range), new XAttribute("Angle", light.Angle),
                light.Direction == null ? null : Vector("R", light.Direction)) : null,
            state.Media is { } media ? new XElement("Media", new XAttribute("Source", media.Source),
                new XAttribute("Fov", media.Fov), new XAttribute("Range", media.Range)) : null);
    }

    private static SavedProp ReadProp(XElement element)
    {
        XElement lamp = element.Element("Light");
        XElement screen = element.Element("Media");
        PropLightSettings light = lamp == null ? null : new(
            (int?)lamp.Attribute("Mode") ?? 0, (string)lamp.Attribute("Color") ?? "#FFFFFF",
            (float?)lamp.Attribute("Intensity") ?? 1f, (float?)lamp.Attribute("Range") ?? 10f,
            (float?)lamp.Attribute("Angle") ?? 50f, lamp.Attribute("Rx") == null ? null : Vector(lamp, "R"));
        MediaSettings media = screen == null ? null : new(
            (int?)screen.Attribute("Source") ?? 0, (float?)screen.Attribute("Fov")
                ?? 60f, (float?)screen.Attribute("Range")
                ?? 100f);

        BuildingObject state = new(
            (int?)element.Attribute("Id") ?? 0, 0, (string)element.Attribute("Asset"), Vector(element, "P"),
            new Rotation4(0f, 0f, 0f, 1f), Vector(element, "S", 1f), (string)element.Attribute("Color") ?? "#FFFFFF",
            (string)element.Attribute("Texture") ?? "", Dynamic: !((bool?)element.Attribute("Kinematic") ?? true),
            Effects: (bool?)element.Attribute("Effects") ?? true, Weld: (int?)element.Attribute("Weld") ?? 0,
            Mass: (float?)element.Attribute("Mass") ?? 10f, Solid: (bool?)element.Attribute("Solid") ?? true,
            Hidden: (bool?)element.Attribute("Hidden") ?? false, Decoration: (int?)element.Attribute("Decoration") ?? 0,
            Media: media, Opacity: (float?)element.Attribute("Opacity") ?? 1f, Light: light,
            Gravity: (bool?)element.Attribute("Gravity"));

        return new SavedProp(state, Vector(element, "R"), Vector(element, "V", 0f), Vector(element, "A", 0f));
    }

    private static XAttribute[] Vector(string prefix, Point3 value) =>
        [new(prefix + "x", value.X), new(prefix + "y", value.Y), new(prefix + "z", value.Z)];

    private static Point3 Vector(XElement element, string prefix, float? fallback = null) => new(
        Component(
            element,
            prefix + "x",
            fallback), Component(element, prefix + "y", fallback), Component(element, prefix + "z", fallback));

    private static float Component(XElement element, string name, float? fallback) =>
        (float?)element.Attribute(name) ?? fallback ?? throw new InvalidDataException("Missing prop attribute "
            + name
            + ".");
}
