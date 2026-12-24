using System.Reflection;
using Xunit.Sdk;

namespace ParkingPractice.Tests;

/// <summary>複数条件網羅のため、真偽値の引数のすべての組み合わせを作る。</summary>
public sealed class CombinatorialBooleansAttribute : DataAttribute
{
    /// <inheritdoc/>
    public override IEnumerable<object[]> GetData(MethodInfo testMethod)
    {
        var count = testMethod.GetParameters().Length;
        return Enumerable.Range(0, 1 << count)
            .Select(bits => Enumerable.Range(0, count).Select(i => (object)((bits >> i & 1) == 1)).ToArray());
    }
}
