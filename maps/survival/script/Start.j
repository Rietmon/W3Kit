function Start_Leave takes nothing returns nothing
    local integer i = GetPlayerId(GetTriggerPlayer())
    call Arena_Say(GetPlayerName(GetTriggerPlayer()) + " покидает арену.")
    if udg_Hero[i] != null then
        call RemoveUnit(udg_Hero[i])
        set udg_Hero[i] = null
    endif
endfunction
function Start_Actions takes nothing returns nothing
    local integer i = 0
    call Board_Create()
    loop
        exitwhen i > 3
        if Arena_IsPlaying(i) then
            call Arena_Gold(Player(i), 300)
        endif
        set i = i + 1
    endloop
    set udg_NextDialog = CreateTimerDialog(udg_NextTimer)
    call TimerDialogSetTitle(udg_NextDialog, "Следующая волна")
    call CreateQuestBJ(bj_QUESTTYPE_REQ_DISCOVERED, "Защита обелиска", "Отбейте 15 волн и сохраните обелиск в центре арены. Волны 5, 10 и 15 ведёт босс. Павший герой возвращается через несколько секунд. Золото дают за врагов и за каждую отбитую волну, лавки стоят на плато.", "ReplaceableTextures\\CommandButtons\\BTNIceCrownObelisk.blp")
    call Arena_Say("Защитите |cff80c0ffобелиск рассвета|r. Первая волна через 45 секунд.")
    call Waves_Schedule(45.0)
    call Heroes_Offer()
endfunction
function InitTrig_Start takes nothing returns nothing
    local trigger leave = CreateTrigger()
    local integer i = 0
    call FogMaskEnable(false)
    call FogEnable(false)
    call SetTimeOfDay(12.0)
    call SuspendTimeOfDay(true)
    call SetPlayerState(Player(5), PLAYER_STATE_GIVES_BOUNTY, 1)
    set udg_Crystal = CreateUnit(Player(4), 'n020', 0.0, -256.0, 270.0)
    loop
        exitwhen i > 3
        set udg_Revive[i] = CreateTimer()
        call TriggerRegisterPlayerEvent(leave, Player(i), EVENT_PLAYER_LEAVE)
        set i = i + 1
    endloop
    call TriggerAddAction(leave, function Start_Leave)
    set gg_trg_Start = CreateTrigger()
    call TriggerRegisterTimerEvent(gg_trg_Start, 0.5, false)
    call TriggerAddAction(gg_trg_Start, function Start_Actions)
    set leave = null
endfunction
