// Deaths, the end of a wave, victory and defeat.

// The obelisk is alive: victory, otherwise defeat.
function Finish_Show takes nothing returns nothing
    local integer i = 0
    loop
        exitwhen i > 3
        if Arena_IsPlaying(i) then
            if GetWidgetLife(udg_Crystal) > 0.405 then
                call CustomVictoryBJ(Player(i), true, true)
            else
                call CustomDefeatBJ(Player(i), "The obelisk is destroyed. Wave " + I2S(udg_Wave) + " of 15.")
            endif
        endif
        set i = i + 1
    endloop
endfunction

// Stops the match and shows the result in 5 seconds.
function Finish_Game takes string s returns nothing
    set udg_Over = true
    set udg_Fighting = false
    call PauseTimer(udg_NextTimer)
    call TimerDialogDisplay(udg_NextDialog, false)
    call Board_Update()
    call Arena_Say(s)
    call TimerStart(udg_NextTimer, 5.0, false, function Finish_Show)
endfunction

// Any death: the obelisk, an enemy or a hero.
function Finish_Death takes nothing returns nothing
    local unit u = GetTriggerUnit()
    local player killer = GetOwningPlayer(GetKillingUnit())
    if udg_Over then
        set u = null
        set killer = null
        return
    endif
    if u == udg_Crystal then
        call Finish_Game("|cffff4040The Dawn Obelisk is destroyed.|r")
    elseif IsUnitInGroup(u, udg_Enemies) then
        call GroupRemoveUnit(udg_Enemies, u)
        set udg_Alive = udg_Alive - 1
        if GetKillingUnit() != null and GetPlayerId(killer) < 4 then
            set udg_Kills[GetPlayerId(killer)] = udg_Kills[GetPlayerId(killer)] + 1
        endif
        if udg_Alive == 0 and udg_Fighting then
            set udg_Fighting = false
            if udg_Wave >= 15 then
                call Finish_Game("|cff80ff80Victory! The arena has held.|r")
            else
                call Waves_Reward()
                call Waves_Schedule(25.0)
            endif
        endif
    else
        call Heroes_Fallen(u)
    endif
    set u = null
    set killer = null
endfunction

function InitTrig_Finish takes nothing returns nothing
    set gg_trg_Finish = CreateTrigger()
    call TriggerRegisterAnyUnitEventBJ(gg_trg_Finish, EVENT_PLAYER_UNIT_DEATH)
    call TriggerAddAction(gg_trg_Finish, function Finish_Death)
endfunction
