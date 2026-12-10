using System.Globalization;

namespace RustIQ.Application.Servers;

/// <summary>
/// The servers another site shows on one page, to be matched against RustIQ in one request: by
/// BattleMetrics ID, or by the game address players connect to (host and game port), which is what
/// BattleMetrics and other server lists display.
/// </summary>
public sealed record ServerLookupRequest(
    IReadOnlyList<long> BattleMetricsIds,
    IReadOnlyList<ServerGameAddress> Addresses)
{
    public const int MaxItems = 100;

    private const int MaxHostLength = 255;

    /// <summary>
    /// Parses comma separated query values. Anything malformed is an error, not skipped, so a caller
    /// never mistakes a value it sent wrongly for a server RustIQ does not know.
    /// </summary>
    public static bool TryParse(
        string? battleMetricsIds,
        string? addresses,
        out ServerLookupRequest request,
        out string error)
    {
        request = new ServerLookupRequest([], []);
        var idValues = Split(battleMetricsIds);
        var addressValues = Split(addresses);

        if (idValues.Length + addressValues.Length == 0)
        {
            error = "Give at least one value in battleMetricsIds or addresses.";
            return false;
        }

        if (idValues.Length + addressValues.Length > MaxItems)
        {
            error = $"At most {MaxItems} values in total.";
            return false;
        }

        var ids = new List<long>();
        foreach (var value in idValues)
        {
            if (!long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0)
            {
                error = $"'{value}' is not a BattleMetrics server ID.";
                return false;
            }

            ids.Add(id);
        }

        var parsedAddresses = new List<ServerGameAddress>();
        foreach (var value in addressValues)
        {
            if (!ServerGameAddress.TryParse(value, out var address))
            {
                error = $"'{value}' is not an address of the form host:port.";
                return false;
            }

            parsedAddresses.Add(address);
        }

        request = new ServerLookupRequest(ids.Distinct().ToArray(), parsedAddresses.Distinct().ToArray());
        error = string.Empty;
        return true;
    }

    private static string[] Split(string? values)
    {
        return string.IsNullOrWhiteSpace(values)
            ? []
            : values.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    internal static bool IsValidHost(string host)
    {
        return host.Length is > 0 and <= MaxHostLength
            && host.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or ':');
    }
}

/// <summary>
/// A host and game port. The host is lower case, and an IPv6 host is kept without its brackets.
/// </summary>
public sealed record ServerGameAddress(string Host, int Port)
{
    /// <summary>The address as the caller wrote it, normalized: host:port, or [host]:port for IPv6.</summary>
    public string Key => Host.Contains(':') ? $"[{Host}]:{Port}" : $"{Host}:{Port}";

    public static bool TryParse(string value, out ServerGameAddress address)
    {
        address = new ServerGameAddress(string.Empty, 0);
        var separator = value.LastIndexOf(':');
        if (separator <= 0)
        {
            return false;
        }

        var host = value[..separator];
        if (host.StartsWith('[') && host.EndsWith(']'))
        {
            host = host[1..^1];
        }
        else if (host.Contains(':'))
        {
            // An IPv6 host without brackets can't be told apart from its port.
            return false;
        }

        if (!int.TryParse(value[(separator + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var port)
            || port is < 1 or > 65535
            || !ServerLookupRequest.IsValidHost(host))
        {
            return false;
        }

        address = new ServerGameAddress(host.ToLowerInvariant(), port);
        return true;
    }
}
