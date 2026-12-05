namespace NullServers.Network;

internal enum ModelPart
{
    Head,
    Torso,
    LeftArm,
    RightArm,
    LeftLeg,
    RightLeg
}

internal sealed record ModelParts(
    Point3 Head = null,
    Point3 Torso = null,
    Point3 LeftArm = null,
    Point3 RightArm = null,
    Point3 LeftLeg = null,
    Point3 RightLeg = null)
{
    internal bool Valid => new[] { Head, Torso, LeftArm, RightArm, LeftLeg, RightLeg }.All(value => value == null ||
        PlayerSettings.ValidScale(value));

    internal Point3 Get(ModelPart part) => (part switch
    {
        ModelPart.Head => Head,
        ModelPart.Torso => Torso,
        ModelPart.LeftArm => LeftArm,
        ModelPart.RightArm => RightArm,
        ModelPart.LeftLeg => LeftLeg,
        ModelPart.RightLeg => RightLeg,
        _ => null
    }) ?? new Point3(1f, 1f, 1f);

    internal ModelParts Set(ModelPart part, Point3 value) => part switch
    {
        ModelPart.Head => this with { Head = value },
        ModelPart.Torso => this with { Torso = value },
        ModelPart.LeftArm => this with { LeftArm = value },
        ModelPart.RightArm => this with { RightArm = value },
        ModelPart.LeftLeg => this with { LeftLeg = value },
        ModelPart.RightLeg => this with { RightLeg = value },
        _ => this
    };
}
