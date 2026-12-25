# Script threads

**About:** why JASS code stops halfway without an error, and in what order it runs.
**Read when:** you write large loops, initialization or handlers of events.
**Source:** test maps run in the 1.27b client, forums.

## A thread stops silently
There is no message: the rest of the function and everything that called it does not run. In `main` it means that later systems are not initialized.

- **The operation limit,** about 300,000 operations per thread **(forum)**. Filling large tables and nested loops over units reach it.
- **Reading a local variable that has no value (forum).** Arrays have a default value, locals do not. Give every variable a value where you declare it.
- **Division by zero (untested).** Treat it the same way and check the divisor.

`pjass` finds none of these.

### What to do
- Split heavy work: `ExecuteFunc("Name")`, `TriggerExecute`, `ForForce` and a timer callback start a thread with a new limit **(forum)**. The function takes nothing and returns nothing.
- Do not put a heavy part and the code that must run after it into one thread.
- To find a break, set a mark at the start of a function and clear it at the end. A mark that stays shows where the thread stopped.

```jass
function FillRow takes nothing returns nothing
    local integer i = 0
    loop
        exitwhen i >= 1000
        set udg_Table[udg_Row * 1000 + i] = i
        set i = i + 1
    endloop
endfunction
function Trig_Fill_Actions takes nothing returns nothing
    set udg_Row = 0
    loop
        exitwhen udg_Row >= 8
        call ExecuteFunc("FillRow")
        set udg_Row = udg_Row + 1
    endloop
endfunction
function InitTrig_Fill takes nothing returns nothing
    set gg_trg_Fill = CreateTrigger()
    call TriggerRegisterTimerEvent(gg_trg_Fill, 0.0, false)
    call TriggerAddAction(gg_trg_Fill, function Trig_Fill_Actions)
endfunction
```

## Some calls run your handlers at once
**`SetHeroXP` runs the level event inside the call (game).** The handler works before the next line of the calling function, so it sees the old state.

- Update your variables first, then call the native that causes the event.
- Expect the same from `SetHeroLevel`, `KillUnit`, `UnitDamageTarget`, `UnitAddItem`, `RemoveUnit` and issued orders **(untested)**.

## Initialization
- **Create timer windows, leaderboards and multiboards after the game has started,** from a timer with 0 seconds or later. The World Editor says that timer windows cannot be shown at map initialization, and forums report crashes **(forum)**.
- Create first, update later: an update trigger must not run before the window exists.

## Forum threads on the topic
[operation limits](https://www.hiveworkshop.com/threads/operation-limits.276842/), [variables without a value](https://www.hiveworkshop.com/threads/null-uninitialized-natives-passed-to-functions.246801/), [crashes at initialization](https://www.hiveworkshop.com/threads/desync-crash-on-map-init-but-just-sometimes.325615)
