// The scoreboard in the corner: wave, enemies left, obelisk health, kills of every player.

// Writes text into one cell.
function Board_Cell takes integer row, integer column, string s returns nothing
    local multiboarditem m = MultiboardGetItem(udg_Board, row, column)
    call MultiboardSetItemValue(m, s)
    call MultiboardReleaseItem(m)
    set m = null
endfunction

function Board_Update takes nothing returns nothing
    local integer i = 0
    local integer row = 3
    if udg_Board == null then
        return
    endif
    call Board_Cell(0, 1, I2S(udg_Wave) + " / 15")
    call Board_Cell(1, 1, I2S(udg_Alive))
    call Board_Cell(2, 1, I2S(R2I(GetUnitStatePercent(udg_Crystal, UNIT_STATE_LIFE, UNIT_STATE_MAX_LIFE))) + "%")
    loop
        exitwhen i > 3
        if Arena_IsPlaying(i) then
            call Board_Cell(row, 0, GetPlayerName(Player(i)))
            call Board_Cell(row, 1, I2S(udg_Kills[i]))
            set row = row + 1
        endif
        set i = i + 1
    endloop
endfunction

// Three common rows, then one row per player.
function Board_Create takes nothing returns nothing
    local integer row = 0
    local integer rows = 3 + Arena_Players()
    local multiboarditem m
    set udg_Board = CreateMultiboard()
    call MultiboardSetRowCount(udg_Board, rows)
    call MultiboardSetColumnCount(udg_Board, 2)
    call MultiboardSetTitleText(udg_Board, "Dawn Arena")
    call MultiboardSetItemsStyle(udg_Board, true, false)
    loop
        exitwhen row >= rows
        set m = MultiboardGetItem(udg_Board, row, 0)
        call MultiboardSetItemWidth(m, 0.11)
        call MultiboardReleaseItem(m)
        set m = MultiboardGetItem(udg_Board, row, 1)
        call MultiboardSetItemWidth(m, 0.05)
        call MultiboardReleaseItem(m)
        set row = row + 1
    endloop
    set m = null
    call Board_Cell(0, 0, "|cffffcc00Wave|r")
    call Board_Cell(1, 0, "|cffff8080Enemies left|r")
    call Board_Cell(2, 0, "|cff80c0ffObelisk|r")
    call Board_Update()
    call MultiboardDisplay(udg_Board, true)
endfunction

function InitTrig_Board takes nothing returns nothing
    set gg_trg_Board = CreateTrigger()
    call TriggerRegisterTimerEvent(gg_trg_Board, 1.0, true)
    call TriggerAddAction(gg_trg_Board, function Board_Update)
endfunction
