using Kompanion.Core.Play;

namespace Kompanion.Core.Contracts;

/// <param name="Game">Null when no game is in progress.</param>
/// <param name="Revision">Goes up with every save, so devices can tell whether theirs is current. 0 means never saved.</param>
public record SavedGame(Game? Game, long Revision);

/// <param name="BasedOn">The revision this game was changed from. The save is refused if there is a newer one.</param>
public record SaveGameRequest(Game? Game, long BasedOn);
