using System.Numerics;
using System.Security.Cryptography;
using System.Text;

namespace Honua.Sdk.SharedScenarios.Tests.Suite;

/// <summary>The hash formats of the suite.</summary>
internal static class IdHash
{
    public static string OfNumbers(IEnumerable<long> numbers) => OfNumbers(numbers.Select(number => (BigInteger)number));

    public static string OfNumbers(IEnumerable<BigInteger> numbers)
        => OfText(numbers.Order().Select(number => number.ToString(CultureInfo.InvariantCulture)));

    public static string OfText(IEnumerable<string> parts)
        => OfBytes(Encoding.UTF8.GetBytes(string.Join(',', parts)));

    public static string OfBytes(byte[] content) => Convert.ToHexStringLower(SHA256.HashData(content));
}
