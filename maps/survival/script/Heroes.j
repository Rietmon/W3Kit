// Hero choice in a dialog at the start, death and return.

// Player i gets hero k, two potions and the camera on the hero.
function Heroes_Give takes integer i, integer k returns nothing
    local player p = Player(i)
    local unit u
    if udg_Hero[i] != null or udg_Over then
        set p = null
        return
    endif
    set u = CreateUnit(p, udg_HeroType[k], -192.0 + 128.0 * i, -640.0, 90.0)
    set udg_Hero[i] = u
    call DialogDisplay(p, udg_Pick[i], false)
    call UnitAddItemById(u, 'I001')
    call UnitAddItemById(u, 'I002')
    call SelectUnitForPlayerSingle(u, p)
    call PanCameraToTimedForPlayer(p, GetUnitX(u), GetUnitY(u), 0.0)
    call Arena_Say(GetPlayerName(p) + ": |cffffcc00" + udg_HeroName[k] + "|r")
    set u = null
    set p = null
endfunction

function Heroes_Click takes nothing returns nothing
    local integer i = GetPlayerId(GetTriggerPlayer())
    local integer k = 0
    loop
        exitwhen k > 3
        if GetClickedButton() == udg_PickButton[i * 4 + k] then
            call Heroes_Give(i, k)
        endif
        set k = k + 1
    endloop
endfunction

// Anyone who did not choose gets a random hero.
function Heroes_GiveRest takes nothing returns nothing
    local integer i = 0
    loop
        exitwhen i > 3
        if Arena_IsPlaying(i) and udg_Hero[i] == null then
            call Heroes_Give(i, GetRandomInt(0, 3))
        endif
        set i = i + 1
    endloop
endfunction

// Shows every player a dialog with four heroes.
function Heroes_Offer takes nothing returns nothing
    local integer i = 0
    local integer k
    loop
        exitwhen i > 3
        if Arena_IsPlaying(i) then
            set udg_Pick[i] = DialogCreate()
            call DialogSetMessage(udg_Pick[i], "Choose your hero")
            set k = 0
            loop
                exitwhen k > 3
                set udg_PickButton[i * 4 + k] = DialogAddButton(udg_Pick[i], udg_HeroName[k], 0)
                set k = k + 1
            endloop
            call TriggerRegisterDialogEvent(gg_trg_Heroes, udg_Pick[i])
            call DialogDisplay(Player(i), udg_Pick[i], true)
        endif
        set i = i + 1
    endloop
endfunction

// A revival timer has expired: find whose it is and return the hero.
function Heroes_Revive takes nothing returns nothing
    local integer i = 0
    loop
        exitwhen i > 3
        if udg_Revive[i] == GetExpiredTimer() and udg_Hero[i] != null and not udg_Over then
            call ReviveHero(udg_Hero[i], -192.0 + 128.0 * i, -640.0, true)
            call SetUnitState(udg_Hero[i], UNIT_STATE_MANA, GetUnitState(udg_Hero[i], UNIT_STATE_MAX_MANA))
            call SelectUnitForPlayerSingle(udg_Hero[i], Player(i))
            call PanCameraToTimedForPlayer(Player(i), -192.0 + 128.0 * i, -640.0, 0.5)
        endif
        set i = i + 1
    endloop
endfunction

// The higher the level, the longer the wait.
function Heroes_Fallen takes unit u returns nothing
    local integer i = GetPlayerId(GetOwningPlayer(u))
    local integer wait
    if i > 3 or u != udg_Hero[i] or udg_Over then
        return
    endif
    set wait = 8 + 2 * GetHeroLevel(u)
    call Arena_Say("|cffff8080" + GetPlayerName(Player(i)) + ": the hero has fallen.|r Returns in " + I2S(wait) + " s.")
    call TimerStart(udg_Revive[i], I2R(wait), false, function Heroes_Revive)
endfunction

function InitTrig_Heroes takes nothing returns nothing
    set udg_HeroType[0] = 'H001'
    set udg_HeroName[0] = "Dawn Guardian"
    set udg_HeroType[1] = 'H002'
    set udg_HeroName[1] = "Ice Enchantress"
    set udg_HeroType[2] = 'O001'
    set udg_HeroName[2] = "Blade Master"
    set udg_HeroType[3] = 'E001'
    set udg_HeroName[3] = "Moon Huntress"
    set gg_trg_Heroes = CreateTrigger()
    call TriggerAddAction(gg_trg_Heroes, function Heroes_Click)
endfunction
