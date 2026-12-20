namespace ActionEffectRangeReborn.Actions.Enums;

/// <summary>
/// The "ActionCategory" of the action sheet. The values are the row ids of the sheet
/// (verified against Lumina.Excel.Sheets.ActionCategory).
/// </summary>
public enum ActionCategory : uint
{
    Invalid = 0,
    AutoAttack = 1,
    Spell = 2,
    Weaponskill = 3,
    Ability = 4,
    Item = 5,
    DoLAbility = 6,
    DoHAbility = 7,
    Event = 8,
    LimitBreak = 9,
    System1 = 10,
    System2 = 11,
    Mount = 12,
    Special = 13,
    ItemManipulation = 14,
    /// <summary>Limit Break (as opposed to <see cref="LimitBreak"/>).</summary>
    LimitBreakAlt = 15,
    Artillery = 17,
}
