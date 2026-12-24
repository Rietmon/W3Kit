// Helpers used by the other files.
// Players 0-3 are people, 4 is the obelisk, 5 is the horde. Slots are set in the map settings.

function Arena_IsPlaying takes integer i returns boolean
    return GetPlayerSlotState(Player(i)) == PLAYER_SLOT_STATE_PLAYING and GetPlayerController(Player(i)) == MAP_CONTROL_USER
endfunction

// How many people are playing.
function Arena_Players takes nothing returns integer
    local integer i = 0
    local integer n = 0
    loop
        exitwhen i > 3
        if Arena_IsPlaying(i) then
            set n = n + 1
        endif
        set i = i + 1
    endloop
    return n
endfunction

// A message for all people.
function Arena_Say takes string s returns nothing
    local integer i = 0
    loop
        exitwhen i > 3
        call DisplayTimedTextToPlayer(Player(i), 0.0, 0.0, 10.0, s)
        set i = i + 1
    endloop
endfunction

function Arena_Gold takes player p, integer n returns nothing
    call SetPlayerState(p, PLAYER_STATE_RESOURCE_GOLD, GetPlayerState(p, PLAYER_STATE_RESOURCE_GOLD) + n)
endfunction

function InitTrig_Common takes nothing returns nothing
endfunction
