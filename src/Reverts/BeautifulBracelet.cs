using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Enchantments;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Vfx;

namespace CustomBalance.Reverts;

/// <summary>
/// Beautiful Bracelet (华美手镯): choose 4 cards to enchant with Swift 2 upon pickup
/// instead of enchanting 4 random cards. Values come from the relic's DynamicVars.
/// </summary>
internal static class BeautifulBracelet
{
    public const int CardCount = 4;
    public const int SwiftAmount = 2;
    private static Type? _braceletType;

    public static void Install(Harmony harmony)
    {
        _braceletType = TypeLookup.Find<RelicModel>(
            "MegaCrit.Sts2.Core.Models.Relics.BeautifulBracelet", "BeautifulBracelet")
            ?? throw new TypeLoadException("BeautifulBracelet (RelicModel) was not found in sts2.dll");

        MethodInfo afterObtained = TypeLookup.RequireMethod(_braceletType, "AfterObtained");
        harmony.Patch(afterObtained,
            new HarmonyMethod(typeof(BeautifulBracelet), nameof(AfterObtainedPrefix)));
    }

    private static bool IsBracelet(RelicModel relic)
    {
        return _braceletType != null && _braceletType.IsInstanceOfType(relic);
    }

    private static bool AfterObtainedPrefix(object __instance, ref Task __result)
    {
        if (!Config.IsEnabled(RevertIds.BeautifulBracelet) ||
            __instance is not RelicModel relic || !IsBracelet(relic))
        {
            return true;
        }

        __result = ChooseAndEnchant(relic);
        return false;
    }

    private static async Task ChooseAndEnchant(RelicModel relic)
    {
        try
        {
            Player player = relic.Owner;
            EnchantmentModel swift = ModelDb.Enchantment<Swift>();
            int count = GetVarInt(relic, "Cards", CardCount);
            int amount = GetVarInt(relic, "Swift", SwiftAmount);

            CardSelectorPrefs prefs = new CardSelectorPrefs(CardSelectorPrefs.EnchantSelectionPrompt, count);
            IEnumerable<CardModel> selected = await CardSelectCmd.FromDeckForEnchantment(player, swift, amount, prefs);

            int enchanted = 0;
            foreach (CardModel card in selected)
            {
                if (card == null || !swift.CanEnchant(card))
                {
                    continue;
                }

                CardCmd.Enchant<Swift>(card, amount);
                NCardEnchantVfx? vfx = NCardEnchantVfx.Create(card);
                if (vfx != null)
                {
                    NRun.Instance?.GlobalUi.CardPreviewContainer.AddChildSafely(vfx);
                }
                enchanted++;
            }

            Log.Info($"[CustomBalance] Beautiful Bracelet: player chose {enchanted} card(s), Swift {amount}.", 2);
        }
        catch (Exception ex)
        {
            Log.Error($"[CustomBalance] Beautiful Bracelet choose-and-enchant failed: {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}", 2);
        }
    }

    private static int GetVarInt(RelicModel relic, string key, int fallback)
    {
        try
        {
            if (relic.DynamicVars.TryGetValue(key, out DynamicVar? var) && var != null && var.IntValue > 0)
            {
                return var.IntValue;
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[CustomBalance] Could not read BeautifulBracelet var '{key}': {ex.Message}; using {fallback}.", 2);
        }
        return fallback;
    }
}
