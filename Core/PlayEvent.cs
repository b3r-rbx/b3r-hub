namespace B3RHub.Core;

public readonly record struct PlayEvent(double Time, EventKind Kind, int NoteId, KeyStroke Key);
