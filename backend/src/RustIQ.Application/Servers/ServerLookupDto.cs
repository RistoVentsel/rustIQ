namespace RustIQ.Application.Servers;

/// <summary>
/// The servers RustIQ found, keyed by the value they were asked for. A value with no match is left
/// out, so a missing key means RustIQ has no listed server for it.
/// </summary>
public sealed record ServerLookupDto(
    IReadOnlyDictionary<string, ServerListItemDto> ByBattleMetricsId,
    IReadOnlyDictionary<string, ServerListItemDto> ByAddress);
