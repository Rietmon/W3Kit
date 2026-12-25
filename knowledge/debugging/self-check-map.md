# A map that checks itself

**About:** how to get facts out of the game: a small map measures something and writes the answer into the replay.
**Read when:** something fails only in the game, or you need to know how the engine behaves.
**Source:** used many times with the 1.27b client.

A simulator or a check of files repeats your own assumptions. It cannot show data that the game lost while loading or an order that it refuses. A map of one minute can.

## How it works
1. The script does the check and calls `SyncStoredInteger` for every result.
2. The call is sent like a player action, so the game saves it in `replay\LastReplay.w3g` **(game)**.
3. After leaving the map, read the keys from the replay with [read-sync.mjs](read-sync.mjs).

```jass
function Check_Say takes string text returns nothing
    call StoreInteger(udg_Cache, "auto", text, 1)
    if GetLocalPlayer() == Player(0) then
        call SyncStoredInteger(udg_Cache, "auto", text)
    endif
endfunction
function Check_Ability takes unit u, integer id, string name returns nothing
    call UnitAddAbility(u, id)
    if GetUnitAbilityLevel(u, id) > 0 then
        call Check_Say("ok:" + name)
    else
        call Check_Say("lost:" + name)
    endif
endfunction
function Trig_Check_Actions takes nothing returns nothing
    local unit u = CreateUnit(Player(0), 'Hpal', 0.0, 0.0, 270.0)
    set udg_Cache = InitGameCache("check.w3v")
    call Check_Ability(u, 'A000', "A000")
    set u = null
endfunction
function InitTrig_Check takes nothing returns nothing
    set gg_trg_Check = CreateTrigger()
    call TriggerRegisterTimerEvent(gg_trg_Check, 2.0, false)
    call TriggerAddAction(gg_trg_Check, function Trig_Check_Actions)
endfunction
```

```powershell
node knowledge/debugging/read-sync.mjs "C:/Games/Warcraft III/replay/LastReplay.w3g"
```

Clicks of the player are in the replay too, so you can also see whether a button gave an order.

## Make it useful
- **Change one thing at a time.** Compare a stock object, a stock object with one change and your own object side by side.
- **Record every failure,** not the first few, and record what passed as well. Otherwise a silent stop looks like success.
- **Record the end** as a separate key: no key means that the script was stopped.
- **Show the result on the screen,** so that the person sees whether to send the replay.
- **Keep it within a minute.** Ask for mouse clicks only where a script cannot press, for example inside a [spell book](../objects/spellbooks.md).
- **There is one last replay.** Read it before the next game, it is overwritten.

## False alarms of the test itself
- Effects of one check spoil the next: a stun, a slow, a delayed teleport, an occupied place. Reset the unit and wait.
- An accepted order is not a result, see [casting](../script/casting.md).
- Give time for walking, turning and building. A failure by time is not a failure of the ability.
- `SPELL_EFFECT` also comes from helper units, compare the ability.
