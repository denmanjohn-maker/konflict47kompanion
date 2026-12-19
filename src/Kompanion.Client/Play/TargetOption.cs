using Kompanion.Core.Guide;

namespace Kompanion.Client.Play;

/// <summary>A unit the guide can be told is being shot at, with the name the player knows it by.</summary>
public record TargetOption(string Name, GuideTarget Target);
