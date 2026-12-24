using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace ParkingPractice.Connection;

/// <summary>PCのネットワーク接続の候補。</summary>
public sealed record AddressCandidate(IPAddress Address, bool IsUp, bool IsLoopback, bool HasGateway);

/// <summary>端末から接続できそうなPCのアドレスを選ぶ。</summary>
public static class AddressSelector
{
    /// <summary>このPCで使えるアドレスを、つながりやすい順に返す。</summary>
    public static IReadOnlyList<IPAddress> GetLocalAddresses() => Select(
        NetworkInterface.GetAllNetworkInterfaces().SelectMany(network =>
        {
            var properties = network.GetIPProperties();
            var hasGateway = properties.GatewayAddresses.Any(g => !g.Address.Equals(IPAddress.Any));
            return properties.UnicastAddresses.Select(a => new AddressCandidate(
                a.Address,
                network.OperationalStatus == OperationalStatus.Up,
                network.NetworkInterfaceType == NetworkInterfaceType.Loopback,
                hasGateway));
        }));

    /// <summary>
    /// 家庭内のIPv4だけを残す。仮想ネットワークには多くの場合ゲートウェイがないため後ろに回す。
    /// </summary>
    public static IReadOnlyList<IPAddress> Select(IEnumerable<AddressCandidate> candidates) =>
        [.. candidates
            .Where(c => c.IsUp && !c.IsLoopback && IsPrivate(c.Address))
            .OrderByDescending(c => c.HasGateway)
            .Select(c => c.Address)
            .Distinct()];

    /// <summary>家庭内などで使う範囲のIPv4アドレスか。</summary>
    public static bool IsPrivate(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork)
        {
            return false;
        }

        var b = address.GetAddressBytes();
        return b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168);
    }
}
