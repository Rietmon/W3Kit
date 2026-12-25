# Passability

**About:** where units can walk between cliff levels.
**Read when:** you build cliffs, ramps, narrow passages or islands.
**Source:** pathing files of 161 stock maps, terrain of 116 maps.

- **Cliffs that meet only at a corner are closed.** A tile whose corners are on different levels and that is not a complete ramp cannot be walked on. Two plateaus of the same level that touch diagonally look connected but are not.
- **A passage needs whole tiles.** Leave a strip of one level at least one full tile wide, and more for units with a large collision size.
- **A ramp needs a straight edge:** at least 3 terrain corners (256 units) and a step of exactly one level. There is no ramp at a bend. Details are in [map-format.md](../../docs/map-format.md#ramp).
- **Neighboring corners differ by at most 2 levels,** the World Editor rewrites steeper ones.
- **Water:** one level below the bank is shallow, units can walk there but ordinary buildings cannot stand. Two levels below is deep. Which buildings can stand in shallow water is in [buildings](../objects/buildings.md).
- **Trees and gates** block too, but the game adds them when loading: they are not in the pathing file.

## Check it, do not judge by the picture
```powershell
w3kit terrain -p maps/arena --path 0,0,2000,1500
```
The command says whether there is a way on foot. `w3kit render map --layers pathing` shows closed cells. Check every important pair of points after every terrain edit.
