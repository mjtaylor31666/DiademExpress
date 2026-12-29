using System.Numerics;
using System.Threading;
using Dalamud.Game;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using Lumina.Excel.Sheets;

namespace DiademExpress;

internal sealed unsafe class TripEngine : IDisposable
{
    private enum Phase { Idle, Gearset, Teleport, FoundationWalk, FirmamentDialogue, FirmamentWalk, DiademDialogue, Queue, Arrival }
    private readonly Settings config;
    private readonly Navigation nav = new();
    private Phase phase;
    private DateTime deadline, nextTick, notBefore;
    private int start, cancel, attempts, talkSteps;
    private bool ownsWalk, ticketUsed, selectedDestination, confirmed, commenceSent;
    private uint interactionNpc;
    private ulong interactionObject;
    private static readonly Vector3 GatePosition = new(152.999f,-20.0046f,63.7844f);
    private static readonly Vector3 AurvaelPosition = new(-18.5795f,-16f,139.015f);
    private static readonly Vector2 CrystalXZ = new(-63.5f,45f);
    public bool Busy=>phase!=Phase.Idle;
    public bool InDiadem=>TravelRules.IsDiadem(Plugin.Client.TerritoryType);
    public string Status{get;private set;}="Ready. Click Enter Diadem.";
    public string NavStatus=>nav.Available?"vnavmesh installed":"vnavmesh not loaded: walk manually if needed.";
    public string Readiness=>Plugin.Player.IsLoaded?
        (TravelRules.IsGatherer(Plugin.Player.ClassJob.RowId,Plugin.Player.Level)?"Gatherer ready":"Switch to a level 10+ gatherer or select your gearset."):"Log in first.";
    public string Step=>InDiadem?"Inside the Diadem":phase switch
    {
        Phase.Gearset=>"Switching gearset", Phase.Teleport=>"Travel to Foundation",
        Phase.FoundationWalk or Phase.FirmamentDialogue=>"Enter the Firmament",
        Phase.FirmamentWalk=>"Approach Aurvael",Phase.DiademDialogue=>"Request Diadem entry",
        Phase.Queue or Phase.Arrival=>"Enter the duty",_=>"Ready"
    };
    public float Progress=>InDiadem?1f:phase switch {Phase.Gearset=>.1f,Phase.Teleport=>.2f,Phase.FoundationWalk=>.35f,
        Phase.FirmamentDialogue=>.5f,Phase.FirmamentWalk=>.65f,Phase.DiademDialogue=>.8f,Phase.Queue or Phase.Arrival=>.93f,_=>0};
    public TripEngine(Settings config)=>this.config=config;
    public void Request(){if(!Busy)Interlocked.Exchange(ref start,1);}
    public void Cancel()=>Interlocked.Exchange(ref cancel,1);
    public void Dispose(){StopWalk();}
    private static bool Flag(ConditionFlag f)=>Plugin.Conditions[f];
    private static bool Loading=>Flag(ConditionFlag.BetweenAreas)||Flag(ConditionFlag.BetweenAreas51);
    private static bool Unsafe=>!Plugin.Client.IsLoggedIn||Plugin.Client.IsPvP||Plugin.Client.IsGPosing||
        Flag(ConditionFlag.InCombat)||Flag(ConditionFlag.Unconscious)||Flag(ConditionFlag.Mounted)||Flag(ConditionFlag.RidingPillion)||
        Flag(ConditionFlag.InFlight)||Flag(ConditionFlag.Crafting)||Flag(ConditionFlag.PreparingToCraft)||Flag(ConditionFlag.Gathering)||
        Flag(ConditionFlag.Fishing)||Flag(ConditionFlag.TradeOpen)||Flag(ConditionFlag.OccupiedSummoningBell)||
        Flag(ConditionFlag.WatchingCutscene)||Flag(ConditionFlag.WatchingCutscene78)||Flag(ConditionFlag.OccupiedInCutSceneEvent)||
        Flag(ConditionFlag.LoggingOut)||Flag(ConditionFlag.Swimming)||Flag(ConditionFlag.Diving);
    private static bool Duty=>Flag(ConditionFlag.BoundByDuty)||Flag(ConditionFlag.BoundByDuty56)||Flag(ConditionFlag.BoundByDuty95);
    private static bool IsQueued=>Flag(ConditionFlag.InDutyQueue)||Flag(ConditionFlag.WaitingForDuty)||Flag(ConditionFlag.WaitingForDutyFinder);
    private static bool Occupied=>Flag(ConditionFlag.Occupied)||Flag(ConditionFlag.OccupiedInEvent)||Flag(ConditionFlag.OccupiedInQuestEvent)||
        Flag(ConditionFlag.Occupied30)||Flag(ConditionFlag.Occupied33)||Flag(ConditionFlag.Occupied38)||Flag(ConditionFlag.Occupied39);
    private static bool CanStart=>!Unsafe&&!Duty&&!IsQueued&&!Loading&&!Occupied&&!Flag(ConditionFlag.Casting)&&!GameUi.AnyDialogue;
    public void Tick(IFramework framework)
    {
        if(Interlocked.Exchange(ref cancel,0)==1)
        {
            Interlocked.Exchange(ref start,0);
            if(Busy) Finish("Cancelled. If a duty was already queued or a teleport begun, cancel it in the game if desired.");
            return;
        }
        var now=DateTime.UtcNow;
        if(now<nextTick)return;
        nextTick=now.AddMilliseconds(300);
        try
        {
            if(!Busy){if(Interlocked.Exchange(ref start,0)==1)Start();return;}
            if(InDiadem){Finish("Arrived inside the Diadem. Happy gathering!");return;}
            if(now>deadline){Finish("Timed out at "+Step+". "+Status);return;}
            if(!Plugin.Client.IsLoggedIn){Finish("Logged out; stopped.");return;}
            if(Loading||Plugin.Objects.LocalPlayer==null)return;
            if(Unsafe){Finish("Stopped: unsafe character state.");return;}
            // Entering the Diadem can set bound-by-duty briefly ahead of the zone update.
            if(Duty&&phase is not (Phase.Queue or Phase.Arrival or Phase.DiademDialogue)){Finish("Another duty started; stopped.");return;}
            if(IsQueued&&phase is not (Phase.Queue or Phase.Arrival or Phase.DiademDialogue)){Finish("Another duty was queued; stopped.");return;}
            if(now<notBefore)return;
            switch(phase)
            {
                case Phase.Gearset:
                    if(GameUi.AnyDialogue){Finish("Gearset needs manual confirmation; confirm it and try again.");break;}
                    if(TravelRules.IsGatherer(Plugin.Player.ClassJob.RowId,Plugin.Player.Level)) Route();
                    break;
                case Phase.Teleport: CheckTeleport();break;
                case Phase.FoundationWalk: WalkFoundation();break;
                case Phase.FirmamentDialogue: Dialogue(false);break;
                case Phase.FirmamentWalk: WalkAurvael();break;
                case Phase.DiademDialogue: Dialogue(true);break;
                case Phase.Queue: Dialogue(true);break;
                case Phase.Arrival: 
                    if(GameUi.IsOpen("ContentsFinderConfirm")) Status="Waiting for the accepted Diadem duty to start.";
                    break;
            }
        }catch(Exception e){Plugin.Log.Error(e,"DiademExpress trip failed");Finish("Trip stopped: "+e.Message);}
    }
    private void Start()
    {
        if(InDiadem){Status="Already inside the Diadem.";return;}
        if(!CanStart||!Plugin.Player.IsLoaded||Plugin.Objects.LocalPlayer==null){Status="Finish other activities, dismount and close open dialogue first.";return;}
        if(Plugin.Client.ClientLanguage!=ClientLanguage.English){Status="English game client required for verified dialogue labels.";return;}
        if(Plugin.Player.CurrentWorld.RowId!=Plugin.Player.HomeWorld.RowId){Status="Return to your home world before accessing the Firmament.";return;}
        if(Plugin.Party.Length>1){Status="Leave your party before starting this solo trip.";return;}
        if(!QuestManager.IsQuestComplete(TravelRules.TowardsTheFirmament)){Status="Complete the quest Towards the Firmament and unlock the Diadem first.";return;}
        if(nav.Active){Status="vnavmesh is already travelling; stop its current route first.";return;}
        ownsWalk=false;ticketUsed=false;commenceSent=false;selectedDestination=false;confirmed=false;attempts=0;talkSteps=0;
        if(!TravelRules.IsGatherer(Plugin.Player.ClassJob.RowId,Plugin.Player.Level))
        {
            if(config.GathererGearset==0){Status="Equip your Botanist, Miner or Fisher (level 10+) or configure a gatherer gearset.";return;}
            if(!EquipGatherer(config.GathererGearset)){Status="Selected gearset is missing, not a level 10+ gatherer, or could not be equipped.";return;}
            Set(Phase.Gearset,20,"Equipping saved gathering gearset.",700);return;
        }
        Route();
    }
    private static bool EquipGatherer(int number)
    {
        var gs=RaptureGearsetModule.Instance();
        var index=number-1;
        if(gs==null||index<0||index>=100||!gs->IsValidGearset(index))return false;
        var entry=gs->GetGearset(index);
        if(entry==null||!Plugin.Data.GetExcelSheet<ClassJob>().TryGetRow(entry->ClassJob,out var job)||
            !TravelRules.IsGatherer(entry->ClassJob,Plugin.Player.GetClassJobLevel(job)))return false;
        return gs->EquipGearset(index,0)==0;
    }
    private void Route()
    {
        if(Plugin.Client.TerritoryType==TravelRules.Firmament){BeginWalk(true);return;}
        if(Plugin.Client.TerritoryType==TravelRules.Foundation){BeginWalk(false);return;}
        var tp=Telepo.Instance();
        var inv=InventoryManager.Instance();
        if(tp==null||inv==null){Finish("Teleport or inventory service unavailable.");return;}
        var list=tp->UpdateAetheryteList();
        if(list==null){Finish("Unable to read unlocked teleports.");return;}
        foreach(var t in list->AsSpan())
        {
            if(t.AetheryteId!=TravelRules.FoundationAetheryte||t.TerritoryId!=TravelRules.Foundation||t.SubIndex!=0)continue;
            if(t.GilCost>config.TeleportGilLimit||t.GilCost>inv->GetGil()){
                Finish($"Foundation teleport costs {t.GilCost:N0} gil, beyond the available or configured limit.");return;}
            if(!tp->Teleport(t.AetheryteId,t.SubIndex)){Finish("Foundation teleport request failed.");return;}
            Set(Phase.Teleport,75,$"Teleporting to Foundation ({t.GilCost:N0} gil).",600);return;
        }
        Finish("Foundation aetheryte is not unlocked.");
    }
    private void CheckTeleport()
    {
        if(Plugin.Client.TerritoryType==TravelRules.Foundation){BeginWalk(false);return;}
        if(GameUi.IsOpen("SelectYesno"))
        {
            var prompt=GameUi.YesPrompt();if(string.IsNullOrWhiteSpace(prompt))return;
            if(!TravelRules.IsTicketPrompt(prompt)){Finish("Unexpected teleport confirmation; handle it manually.");return;}
            if(!config.UseAetheryteTickets){Status="Choose whether to use a teleport ticket in the game.";return;}
            if(!ticketUsed && GameUi.Yes()){ticketUsed=true;notBefore=DateTime.UtcNow.AddSeconds(1);}
        }
    }
    private void BeginWalk(bool diadem)
    {
        StopWalk();attempts=0;talkSteps=0;interactionNpc=0;interactionObject=0;selectedDestination=false;confirmed=false;
        Set(diadem?Phase.FirmamentWalk:Phase.FoundationWalk,140,diadem?"Navigating to Aurvael.":"Finding the Firmament entrance.",1100);
    }
    private static IGameObject? Npc(uint id)=>Plugin.Objects.FirstOrDefault(x=>x.BaseId==id&&x.ObjectKind==ObjectKind.EventNpc&&x.IsTargetable);
    private static IGameObject? Crystal()=>Plugin.Objects.Where(o=>o.ObjectKind==ObjectKind.Aetheryte&&o.IsTargetable&&
        Vector2.Distance(new(o.Position.X,o.Position.Z),CrystalXZ)<12f).OrderBy(o=>Vector2.DistanceSquared(new(o.Position.X,o.Position.Z),CrystalXZ)).FirstOrDefault();
    private void WalkFoundation()
    {
        if(Plugin.Client.TerritoryType==TravelRules.Firmament){BeginWalk(true);return;}
        if(Plugin.Client.TerritoryType!=TravelRules.Foundation){Finish("Unexpected location; stopped.");return;}
        var player=Plugin.Objects.LocalPlayer!;
        // When arriving at the city's main crystal, the direct Firmament option is fastest.
        var crystal=Crystal();
        var gate=Npc(TravelRules.Thomelin);
        if(crystal!=null&&Vector3.Distance(crystal.Position,player.Position)<=17f &&
            (gate==null||Vector3.Distance(crystal.Position,player.Position)<Vector3.Distance(gate.Position,player.Position)))
            Approach(crystal,crystal.Position,false,Math.Clamp(crystal.HitboxRadius+2.4f,3f,6.5f),"Foundation aetheryte");
        else Approach(gate,GatePosition,false,3.1f,"Gatekeep Thomelin");
    }
    private void WalkAurvael()
    {
        if(Plugin.Client.TerritoryType!=TravelRules.Firmament){Finish("Left the Firmament unexpectedly.");return;}
        Approach(Npc(TravelRules.Aurvael),AurvaelPosition,true,3.1f,"Aurvael");
    }
    private void Approach(IGameObject? target,Vector3 fallback,bool diadem,float range,string name)
    {
        var player=Plugin.Objects.LocalPlayer!;
        if(GameUi.AnyDialogue||Occupied||Flag(ConditionFlag.Casting)){Finish("Another interaction started; stopped.");return;}
        var destination=target?.Position??fallback;
        if(target!=null&&Vector3.Distance(player.Position,destination)<=range)
        {
            StopWalk();
            var system=TargetSystem.Instance();
            if(system==null||target.Address==0||!target.IsValid()||!target.IsTargetable){Finish("Target unavailable.");return;}
            interactionNpc=target.BaseId;interactionObject=target.GameObjectId;Plugin.Targets.Target=target;
            system->OpenObjectInteraction((FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject*)target.Address);
            Set(diadem?Phase.DiademDialogue:Phase.FirmamentDialogue,45,"Interacting with "+name+".",700);
            return;
        }
        if(!nav.Available){Status="Move within interaction range of "+name+" manually (vnavmesh not loaded).";return;}
        if(!nav.Ready){Status="Waiting for vnavmesh to load the navigation mesh.";return;}
        if(nav.Active){if(!ownsWalk)Finish("Another plugin began navigating.");return;}
        if(attempts>=4){Finish("Unable to reach "+name+". Move closer and try again.");return;}
        if(target==null&&Vector3.Distance(player.Position,destination)<4){Finish(name+" is not visible. Check unlock requirements.");return;}
        attempts++;
        if(nav.Walk(destination)){ownsWalk=true;Status="Walking to "+name+".";}
        else Status="Path attempt "+attempts+" failed; retrying.";
        notBefore=DateTime.UtcNow.AddSeconds(2);
    }
    private void Dialogue(bool diadem)
    {
        var territory=Plugin.Client.TerritoryType;
        if(!diadem&&territory==TravelRules.Firmament){BeginWalk(true);return;}
        if(territory!=(diadem?TravelRules.Firmament:TravelRules.Foundation)){Finish("Unexpected zone change.");return;}
        if(GameUi.IsOpen("ContentsFinderConfirm"))
        {
            if(!diadem){Finish("Unexpected duty confirmation.");return;}
            if(commenceSent)return;
            if(GameUi.Commence(out var detail))
            {commenceSent=true;Set(Phase.Arrival,120,"Diadem duty accepted. Waiting for loading.",1000);}
            else if(detail.StartsWith("Unexpected"))Finish(detail);
            else if(detail.Length>0)Status=detail;
            return;
        }
        if(diadem&&Duty){Set(Phase.Arrival,120,"Waiting for Diadem loading.",1000);return;}
        if(diadem&&IsQueued)
        {
            if(phase!=Phase.Queue)Set(Phase.Queue,180,"Queued for the Diadem. Waiting for duty confirmation.",500);
            return;
        }
        if(GameUi.IsOpen("SelectYesno"))
        {
            var prompt=GameUi.YesPrompt();if(string.IsNullOrWhiteSpace(prompt))return;
            if(confirmed){Status="Waiting for the destination to load.";return;}
            if(!TravelRules.IsTravelPrompt(prompt,diadem)){Finish("Unrecognized confirmation: "+prompt);return;}
            if(GameUi.Yes()){confirmed=true;Set(diadem?Phase.Queue:Phase.FirmamentDialogue,diadem?180:70,"Confirmed "+(diadem?"Diadem entry.":"Firmament travel."),1000);}
            return;
        }
        if(GameUi.IsOpen("SelectString")||GameUi.IsOpen("SelectIconString"))
        {
            if(selectedDestination){Status="Waiting for travel option to process.";return;}
            if(GameUi.ChooseMenu(diadem,out var detail))
            {selectedDestination=true;Status="Selected "+detail;notBefore=DateTime.UtcNow.AddSeconds(1);}
            else if(detail.Length>0)Finish(detail);
            return;
        }
        if(GameUi.IsOpen("Talk"))
        {
            // Dialogue is only advanced while the NPC we opened remains targeted.
            var target=Plugin.Targets.Target;
            if(target==null||target.GameObjectId!=interactionObject||target.BaseId!=interactionNpc){Finish("Dialogue target changed; stopped.");return;}
            if(++talkSteps>12){Finish("Dialogue did not reach a travel menu. Check that the Diadem is unlocked.");return;}
            if(GameUi.AdvanceTalk())notBefore=DateTime.UtcNow.AddMilliseconds(800);
            return;
        }
        Status=diadem?"Waiting for Diadem entry menu or duty confirmation.":"Waiting for Firmament travel.";
    }
    private void Set(Phase next,int seconds,string status,int delay)
    {phase=next;Status=status;deadline=DateTime.UtcNow.AddSeconds(seconds);notBefore=DateTime.UtcNow.AddMilliseconds(delay);}
    private void StopWalk(){if(ownsWalk){nav.Stop();ownsWalk=false;}}
    private void Finish(string status){StopWalk();phase=Phase.Idle;Status=status;Plugin.Chat.Print("[DiademExpress] "+status);}
}
