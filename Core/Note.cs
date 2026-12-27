namespace B3RHub.Core;

public readonly record struct Note(double Start, double End, int Pitch, int Velocity, int Part);
