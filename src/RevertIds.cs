using System;
using System.Collections.Generic;

namespace CustomBalance;

/// <summary>
/// Stable identifiers for every independently toggleable revert.
/// These keys are persisted in %AppData%/SlayTheSpire2/mod_configs/CustomBalance.cfg.
/// </summary>
public static class RevertIds
{
    public const string BeautifulBracelet = "RevertBeautifulBracelet";
    public const string SignetRing = "RevertSignetRing";
    public const string Regalite = "RevertRegalite";
    public const string BrilliantScarf = "RevertBrilliantScarf";
    public const string MeatCleaver = "RevertMeatCleaver";
    public const string Null = "RevertNull";
    public const string Synchronize = "RevertSynchronize";
    public const string WahSymphony = "RevertWahSymphony";
    public const string RepeatShot = "RevertRepeatShot";
    public const string MelodicShot = "RevertMelodicShot";

    public const string SynchronizeVersionKey = "SynchronizeCallbackVersion";

    /// <summary>Display metadata for the in-game settings panel, in original upstream order.</summary>
    public static readonly IReadOnlyList<RevertEntry> Entries = new RevertEntry[]
    {
        new(BeautifulBracelet, "华美手镯 / Beautiful Bracelet", "遗物 · 先古",
            "自选 4 张牌附魔迅捷 2（原版为随机 4 张）"),
        new(SignetRing, "图章戒指 / Signet Ring", "遗物 · 先古",
            "拾起时获得 999 金币（原版 888）"),
        new(Regalite, "君王矿石 / Regalite", "遗物 · 储君",
            "每当你生成一张牌获得 2 格挡（原版每回合首次 4 格挡）"),
        new(BrilliantScarf, "艳丽围巾 / Brilliant Scarf", "遗物 · 先古",
            "每回合打出的第 5 张手牌免费（原版第 6 张）"),
        new(MeatCleaver, "切肉刀 / Meat Cleaver", "遗物 · 休整",
            "「烹饪」移除 2 张牌并获得 9 点最大生命（原版 5 点）"),
        new(Null, "空值 / Null", "卡牌 · 故障机器人",
            "施加 2 层虚弱，升级 3 层（原版 1 / 2 层）"),
        new(Synchronize, "同步 / Synchronize", "卡牌 · 故障机器人",
            "可在下方选择历史回调版本（V0_110 / V0_104 / Vanilla）"),
        new(WahSymphony, "哇 交响乐 / Wah Symphony", "卡牌 · 愚者",
            "伤害重新计入「哇」「啾」「叽」三类牌"),
        new(RepeatShot, "重复射击 / Repeat Shot", "卡牌 · 愚者",
            "每箭造成 15 点伤害，升级 20 点（原版 13 / 16）"),
        new(MelodicShot, "旋律射击 / Melodic Shot", "卡牌 · 愚者",
            "升级改为伤害 +1（12→13）且耗能降为 0"),
    };

    public sealed record RevertEntry(string Id, string Name, string Category, string Effect);
}

/// <summary>Historical Synchronize balance versions selectable in the settings panel.</summary>
public enum SynchronizeCallbackVersion
{
    /// <summary>v0.110.0 Beta / original Early Access: 2 (3 upgraded) Focus per unique Orb, no Exhaust.</summary>
    V0_110 = 0,

    /// <summary>v0.104.0–v0.109.x Beta: 2 Focus per unique Orb, Exhaust; upgrade removes Exhaust.</summary>
    V0_104 = 1,

    /// <summary>Vanilla v0.111.1+: 1 (2 upgraded) Focus per unique Orb, no Exhaust.</summary>
    Vanilla = 2,
}
