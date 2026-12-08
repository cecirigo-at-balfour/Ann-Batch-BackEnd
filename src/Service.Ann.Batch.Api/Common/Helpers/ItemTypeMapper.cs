using System.Collections.Frozen;

namespace Service.Ann.Batch.Api.Common.Helpers;

public static class ItemTypeMapper
{
    public static readonly FrozenDictionary<int, (string Code, string Description)> Items =
        new Dictionary<int, (string Code, string Description)>
        {
            [1] = ("contemporary", "Contemporary Announcement"),
            [2] = ("trad_6x9", "Traditional 6X9"),
            [3] = ("trad_9x6", "Traditional 9X6"),
            [4] = ("trad_photo", "Traditional Photo"),
            [5] = ("cont_invite", "Contemporary Party Invite"),
            [6] = ("cont_label", "Contemporary Address Labl"),
            [7] = ("cont_thanks", "Contemp. Thank You-Large"),
            [8] = ("cont_thanks_sm", "Contemp. Thank You-Small"),
            [9] = ("trad_thanks", "Traditional Personal Note"),
            [10] = ("trad_label", "Tradtional Address Label"),
            [11] = ("trad_name", "Traditional Name Cards"),
            [12] = ("tissue", "Tissues"),
            [13] = ("deluxe_name", "Deluxe Name Cards")
        }.ToFrozenDictionary();

    /// <summary>
    /// Obtiene la descripción completa a partir del número (ej. 1 -> "Contemporary Announcement").
    /// </summary>
    public static string GetDescription(int itemType) =>
        Items.TryGetValue(itemType, out var value) ? value.Description : string.Empty;

    /// <summary>
    /// Obtiene la descripción completa a partir de un string numérico (ej. "1" -> "Contemporary Announcement").
    /// Si no es un número del 1 al 13, devuelve el valor original.
    /// </summary>
    public static string GetDescription(string? itemType) =>
        int.TryParse(itemType?.Trim(), out var id) && Items.TryGetValue(id, out var value)
            ? value.Description
            : (itemType?.Trim() ?? string.Empty);

    /// <summary>
    /// Obtiene el código corto a partir del número (ej. 1 -> "contemporary").
    /// </summary>
    public static string GetCode(int itemType) =>
        Items.TryGetValue(itemType, out var value) ? value.Code : string.Empty;

    /// <summary>
    /// Obtiene el código corto a partir de un string numérico (ej. "1" -> "contemporary").
    /// </summary>
    public static string GetCode(string? itemType) =>
        int.TryParse(itemType?.Trim(), out var id) && Items.TryGetValue(id, out var value)
            ? value.Code
            : (itemType?.Trim() ?? string.Empty);
}

