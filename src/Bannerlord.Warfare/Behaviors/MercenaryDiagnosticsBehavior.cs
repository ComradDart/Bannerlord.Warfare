using System.Collections.Generic;
using System.Linq;

using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Party.PartyComponents;
using TaleWorlds.Core;

namespace Warfare.Behaviors
{
    /// <summary>
    /// Diagnostic-only behavior. Does NOT change any mercenary logic.
    /// Writes a focused trace of the mercenary lifecycle to Logs\WarfareMerc.txt,
    /// gated behind the existing Settings.Current.Logging toggle, so we can
    /// reproduce and understand the "endless capture loop / 0-troop respawn /
    /// 1-hero army that never recruits" bugs.
    /// </summary>
    internal sealed class MercenaryDiagnosticsBehavior : CampaignBehaviorBase
    {
        private const string File = "WarfareMerc.txt";

        public override void RegisterEvents()
        {
            CampaignEvents.MobilePartyCreated.AddNonSerializedListener(this, OnMobilePartyCreated);
            CampaignEvents.MobilePartyDestroyed.AddNonSerializedListener(this, OnMobilePartyDestroyed);
            CampaignEvents.HeroPrisonerTaken.AddNonSerializedListener(this, OnHeroPrisonerTaken);
            CampaignEvents.HeroPrisonerReleased.AddNonSerializedListener(this, OnHeroPrisonerReleased);
            CampaignEvents.HeroKilledEvent.AddNonSerializedListener(this, OnHeroKilled);
            CampaignEvents.OnClanLeaderChangedEvent.AddNonSerializedListener(this, OnClanLeaderChanged);
            CampaignEvents.DailyTickEvent.AddNonSerializedListener(this, OnDailyTick);
        }

        public override void SyncData(IDataStore dataStore) { }

        // ---- helpers -------------------------------------------------------

        private static bool Enabled => Settings.Current != null && Settings.Current.Logging;

        // A "mercenary clan" in this mod is any non-player minor faction.
        private static bool IsMerc(Clan clan) => clan != null && clan.IsMinorFaction && clan != Clan.PlayerClan;

        private static string Stamp => "igday=" + (int)CampaignTime.Now.ToDays;

        private static string HeroStr(Hero h)
        {
            if (h == null) return "null";
            return h.Name?.ToString()
                + "[clan=" + (h.Clan?.Name?.ToString() ?? "none")
                + ",alive=" + h.IsAlive
                + ",prisoner=" + h.IsPrisoner
                + ",hasParty=" + (h.PartyBelongedTo != null)
                + ",isPartyLeader=" + h.IsPartyLeader + "]";
        }

        private static string PartyStr(MobileParty p)
        {
            if (p == null) return "null";
            return "'" + (p.Name?.ToString() ?? "?") + "'"
                + "[members=" + p.MemberRoster?.TotalManCount
                + ",prisoners=" + p.PrisonRoster?.TotalManCount
                + ",army=" + (p.Army != null)
                + ",mapEvent=" + (p.MapEvent != null)
                + ",siege=" + (p.SiegeEvent != null)
                + ",active=" + p.IsActive + "]";
        }

        private static void Write(string message) => SubModule.Log(Stamp + " " + message, File);

        // ---- event handlers -----------------------------------------------

        private void OnMobilePartyCreated(MobileParty mobileParty)
        {
            if (!Enabled || mobileParty == null || !IsMerc(mobileParty.ActualClan)) return;
            Write("PARTY_CREATED leader=" + HeroStr(mobileParty.LeaderHero) + " party=" + PartyStr(mobileParty));
        }

        private void OnMobilePartyDestroyed(MobileParty mobileParty, PartyBase destroyerParty)
        {
            if (!Enabled || mobileParty == null || !IsMerc(mobileParty.ActualClan)) return;
            Write("PARTY_DESTROYED leader=" + HeroStr(mobileParty.LeaderHero)
                + " destroyedParty=" + PartyStr(mobileParty)
                + " destroyer=" + (destroyerParty?.Name?.ToString() ?? "null")
                + "/" + (destroyerParty?.MapFaction?.Name?.ToString() ?? "?"));
        }

        private void OnHeroPrisonerTaken(PartyBase capturerParty, Hero prisoner)
        {
            if (!Enabled || prisoner == null || !IsMerc(prisoner.Clan)) return;
            Write("PRISONER_TAKEN prisoner=" + HeroStr(prisoner)
                + " capturer=" + (capturerParty?.Name?.ToString() ?? "null")
                + "/" + (capturerParty?.MapFaction?.Name?.ToString() ?? "?"));
        }

        private void OnHeroPrisonerReleased(Hero prisoner, PartyBase capturerParty, IFaction capturerFaction, EndCaptivityDetail detail, bool isRansomedByPlayer)
        {
            if (!Enabled || prisoner == null || !IsMerc(prisoner.Clan)) return;
            Write("PRISONER_RELEASED prisoner=" + HeroStr(prisoner) + " detail=" + detail);
        }

        private void OnHeroKilled(Hero victim, Hero killer, KillCharacterAction.KillCharacterActionDetail detail, bool showNotification)
        {
            if (!Enabled || victim == null || !IsMerc(victim.Clan)) return;
            Write("HERO_KILLED victim=" + HeroStr(victim) + " killer=" + (killer?.Name?.ToString() ?? "null")
                + " detail=" + detail
                + " clanHeroesLeft=" + (victim.Clan?.Heroes?.Count(h => h.IsAlive) ?? 0)
                + " clanEliminated=" + (victim.Clan?.IsEliminated ?? true));
        }

        private void OnClanLeaderChanged(Hero oldLeader, Hero newLeader)
        {
            if (!Enabled || newLeader == null || !IsMerc(newLeader.Clan)) return;
            Write("CLAN_LEADER_CHANGED clan=" + newLeader.Clan?.Name
                + " old=" + HeroStr(oldLeader) + " new=" + HeroStr(newLeader));
        }

        private void OnDailyTick()
        {
            if (!Enabled) return;
            IEnumerable<Clan> mercs = Clan.NonBanditFactions.Where(IsMerc).Where(c => !c.IsEliminated);
            int clanCount = 0;
            foreach (Clan clan in mercs)
            {
                clanCount++;
                List<WarPartyComponent> parties = clan.WarPartyComponents?.ToList() ?? new List<WarPartyComponent>();
                int totalTroops = parties.Sum(w => w.MobileParty?.MemberRoster?.TotalManCount ?? 0);
                Write("CENSUS clan='" + clan.Name + "' leader=" + HeroStr(clan.Leader)
                    + " heroes=" + (clan.Heroes?.Count ?? 0)
                    + " parties=" + parties.Count
                    + " totalTroops=" + totalTroops);
                foreach (WarPartyComponent w in parties)
                {
                    Write("  CENSUS_PARTY leader=" + HeroStr(w.Leader) + " party=" + PartyStr(w.MobileParty));
                }
            }
            Write("CENSUS_SUMMARY mercClans=" + clanCount);
        }
    }
}
