// EXPECT: CS0518
// C# 9 init-only setters need System.Runtime.CompilerServices.IsExternalInit, which Unity's .NET Standard 2.1 lacks.
public class InitAccessor { public int X { get; init; } }
