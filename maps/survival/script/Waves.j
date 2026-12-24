// Fifteen waves of enemies. Waves 5, 10 and 15 are led by a boss.

// The count is for one player, each additional player adds half of it.
function Waves_Count takes integer n returns integer
    return R2I(n * (0.5 + 0.5 * Arena_Players()) + 0.5)
endfunction

// How many gates are open: the later the wave, the more.
function Waves_Gates takes nothing returns integer
    if udg_Wave < 4 then
        return 1
    elseif udg_Wave < 8 then
        return 2
    elseif udg_Wave < 12 then
        return 3
    endif
    return 4
endfunction

function Waves_Attack takes unit u returns nothing
    call IssuePointOrder(u, "attack", GetUnitX(udg_Crystal), GetUnitY(udg_Crystal))
endfunction

// Spreads the enemies evenly over the open gates.
function Waves_Spawn takes integer id, integer count returns nothing
    local integer i = 0
    local integer gates = Waves_Gates()
    local rect r
    local unit u
    loop
        exitwhen i >= count
        set r = udg_Gate[ModuloInteger(udg_GateShift + ModuloInteger(i, gates), 4)]
        set u = CreateUnit(Player(5), id, GetRandomReal(GetRectMinX(r), GetRectMaxX(r)), GetRandomReal(GetRectMinY(r), GetRectMaxY(r)), 270.0)
        call GroupAddUnit(udg_Enemies, u)
        set udg_Alive = udg_Alive + 1
        call Waves_Attack(u)
        set i = i + 1
    endloop
    set r = null
    set u = null
endfunction

function Waves_Title takes string s returns nothing
    call Arena_Say("|cffffcc00Wave " + I2S(udg_Wave) + ".|r " + s)
endfunction

// Announces and spawns the next wave.
function Waves_Begin takes nothing returns nothing
    local integer w
    if udg_Over or udg_Fighting then
        return
    endif
    call Heroes_GiveRest()
    call TimerDialogDisplay(udg_NextDialog, false)
    set udg_Fighting = true
    set udg_Wave = udg_Wave + 1
    set udg_GateShift = GetRandomInt(0, 3)
    set w = udg_Wave
    if w == 1 then
        call Waves_Title("Risen dead.")
        call Waves_Spawn('n001', Waves_Count(6))
    elseif w == 2 then
        call Waves_Title("Crypt spiders.")
        call Waves_Spawn('n002', Waves_Count(7))
    elseif w == 3 then
        call Waves_Title("Bone archers strike from afar.")
        call Waves_Spawn('n003', Waves_Count(4))
        call Waves_Spawn('n001', Waves_Count(4))
    elseif w == 4 then
        call Waves_Title("Ghouls, from two sides at once.")
        call Waves_Spawn('n004', Waves_Count(8))
    elseif w == 5 then
        call Waves_Title("|cffff4040Boss: The Butcher.|r")
        call Waves_Spawn('n005', 1)
        call Waves_Spawn('n001', Waves_Count(5))
    elseif w == 6 then
        call Waves_Title("Bone reavers.")
        call Waves_Spawn('n006', Waves_Count(9))
    elseif w == 7 then
        call Waves_Title("Web weavers covered by ghouls.")
        call Waves_Spawn('n007', Waves_Count(6))
        call Waves_Spawn('n004', Waves_Count(4))
    elseif w == 8 then
        call Waves_Title("Rabid beasts, fast and hungry.")
        call Waves_Spawn('n008', Waves_Count(11))
    elseif w == 9 then
        call Waves_Title("Abyss spawn.")
        call Waves_Spawn('n009', Waves_Count(9))
    elseif w == 10 then
        call Waves_Title("|cffff4040Boss: Gatekeeper of Hell.|r")
        call Waves_Spawn('n010', 1)
        call Waves_Spawn('n008', Waves_Count(6))
    elseif w == 11 then
        call Waves_Title("Rotting brutes.")
        call Waves_Spawn('n011', Waves_Count(9))
    elseif w == 12 then
        call Waves_Title("From every side: snipers and reavers.")
        call Waves_Spawn('n012', Waves_Count(7))
        call Waves_Spawn('n006', Waves_Count(7))
    elseif w == 13 then
        call Waves_Title("Hell hunters.")
        call Waves_Spawn('n013', Waves_Count(11))
    elseif w == 14 then
        call Waves_Title("Fire golems.")
        call Waves_Spawn('n014', Waves_Count(8))
    else
        call Waves_Title("|cffff4040The last battle: Destroyer of Worlds.|r")
        call Waves_Spawn('n015', 1)
        call Waves_Spawn('n013', Waves_Count(6))
    endif
    call Board_Update()
endfunction

// Starts the countdown to the next wave.
function Waves_Schedule takes real delay returns nothing
    call TimerStart(udg_NextTimer, delay, false, function Waves_Begin)
    call TimerDialogDisplay(udg_NextDialog, true)
endfunction

// Gold and experience for everyone, a repair for the obelisk.
function Waves_Reward takes nothing returns nothing
    local integer i = 0
    local integer bonus = 80 + 15 * udg_Wave
    loop
        exitwhen i > 3
        if Arena_IsPlaying(i) then
            call Arena_Gold(Player(i), bonus)
            if udg_Hero[i] != null then
                call AddHeroXP(udg_Hero[i], 20 * udg_Wave, true)
            endif
        endif
        set i = i + 1
    endloop
    call SetWidgetLife(udg_Crystal, GetWidgetLife(udg_Crystal) + 800.0)
    call Arena_Say("Wave repelled. The obelisk is restored by 20%. Everyone gets |cffffcc00" + I2S(bonus) + "|r gold.")
endfunction

// An enemy that went idle marches to the obelisk again.
function Waves_Push takes nothing returns nothing
    if GetUnitCurrentOrder(GetEnumUnit()) == 0 then
        call Waves_Attack(GetEnumUnit())
    endif
endfunction

function Waves_PushAll takes nothing returns nothing
    if udg_Fighting and not udg_Over then
        call ForGroup(udg_Enemies, function Waves_Push)
    endif
endfunction

function InitTrig_Waves takes nothing returns nothing
    set udg_Gate[0] = gg_rct_gate_N
    set udg_Gate[1] = gg_rct_gate_E
    set udg_Gate[2] = gg_rct_gate_S
    set udg_Gate[3] = gg_rct_gate_W
    set gg_trg_Waves = CreateTrigger()
    call TriggerRegisterTimerEvent(gg_trg_Waves, 5.0, true)
    call TriggerAddAction(gg_trg_Waves, function Waves_PushAll)
endfunction
