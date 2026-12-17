// EXPECT: CS8773
// Unity 6.3 compiles with C# 9: C# 10 syntax must be rejected.
namespace UccSample.FileScoped;
public record struct Point(int X, int Y);
