using Kompanion.Core.Forces;

namespace Kompanion.Core.Contracts;

/// <param name="Revision">Goes up with every save.</param>
public record SavedForce(Force Force, long Revision);

/// <param name="BasedOn">The revision this was changed from, or 0 for a new list. The save is refused if there is a newer one.</param>
public record SaveForceRequest(Force Force, long BasedOn);
