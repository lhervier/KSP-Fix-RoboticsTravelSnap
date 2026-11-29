# Robotics Travel Snap Fix

> [!IMPORTANT]
> **This mod is no longer maintained here.** It has been merged into **[No More Workarounds](https://github.com/lhervier/KSP-Fix-NoMoreWorkarounds)**,
> a single pack of fixes for KSP 1.12: this fix now lives in [its documentation](https://github.com/lhervier/KSP-Fix-NoMoreWorkarounds/tree/main/docs/robotics/robotics-travel-snap).
>
> If you installed it, remove its `GameData/KSPFixRoboticsTravelSnap` folder before installing No More Workarounds,
> or its patches would be applied twice.

**⚠️ Not finished yet.** This is a new fix, not a finished mod. The code and the conclusions on this page can still change.

A fix for stock KSP 1.12, kept as small as possible: a few Harmony patches, in one source file. It is a mod of its own,
built on top of [KSP Community Fixes](https://github.com/KSPModdingLibs/KSPCommunityFixes), the base most players run.
Here is what it fixes:

> **A robotic part that was moving when you saved, or when you started a time warp, snaps when the game resumes.** A
> piston rushes to its target extension at full force, a hinge or a rotation servo catches up at several times its
> speed, and the whole vessel jolts, lurches or jumps.

<img src="imgs/load-stock.gif" width="640" alt="A piston carrying a full fuel tank on Minmus, saved while extending, then reloaded: the piston shoots out, the whole vessel leaves the ground and the surface speed on the navball rises">

*KSP 1.12.5 with the Breaking Ground expansion and KSP Community Fixes 1.41.1, without this mod, the protocol of
[Saving while a piston moves](#saving-while-a-piston-moves), steps 1 to 3.*

A piston, a hinge or a rotation servo moves towards its target through an intermediate target that the game moves at
the part's traverse speed. The game neither saves that intermediate target nor stops it while the vessel is on rails:
see [The culprit](#the-culprit). This mod saves it, and keeps it still while the vessel is on rails.

**How this was made.** The investigation and the code were written with Claude, Anthropic's AI
assistant. Everything here was reviewed and validated by a human — me. I am saying so up front, because
contributions made with an AI deserve a closer look than others, and because some people would rather
stop reading here. That look should be quick: the stock code involved is named and quoted on this page, and the fix
is one source file of a few patches, each a few lines long.

## Why it matters

The cases shown here are built to be seen: a slow piston, a hinge or a rotation servo under a heavy load, a save or a
time warp started right in the middle of their travel, on Minmus where a jolt sends the whole vessel up. On their own,
they look like an odd corner case.

They are not. As soon as a vessel carries robotic parts and some weight, its pistons, hinges and rotation servos are
often moving: an arm on its way to a docking port, a crane lifting a tank, a turret or a boom turning on a rotation
servo, a rover's suspension made of hinges. The game lets you save at any time, quickload, leave a vessel behind and
come back to it, or start a time warp, and it does not wait for them to stop. When the vessel comes back, every moving
part snaps towards where the game thinks it should be by now, and the vessel jolts.
Each jolt is small; together with the others a vessel takes when it is loaded or comes off rails, it is what makes
robotic vessels unstable.

This mod alone does not make loading smooth. It removes one of the causes, and is meant to be used with the other
fixes for the same moment, such as [Terrain Precision Fix](https://github.com/lhervier/KSP-Fix-TerrainPrecision) and
[Robotics Load Shift Fix](https://github.com/lhervier/KSP-Fix-RoboticsLoadShift): it is their effects put together that
make a vessel come back as it was left.

## The culprit

A piston (`ModuleRoboticServoPiston`) does not drive its moving part to the target extension the player sets
(`targetExtension`) in one go. `OnFixedUpdate` moves an intermediate target, `driveTargetPosition`, towards it by
`traverseVelocity` per second, and the motor, a capped spring on the servo's joint, pulls the moving part towards that
intermediate target. A hinge (`ModuleRoboticServoHinge`) and a rotation servo (`ModuleRoboticRotationServo`) do the
same with `driveTargetAngle`. The intermediate target is not a persistent field: it is lost when the game is saved.
Two things go wrong with it, and the stock code handles the first one differently for a piston, and for a hinge or a
rotation servo.

**When the part starts, after a load.** The piston sets its intermediate target on the final target extension:

```csharp
// ModuleRoboticServoPiston.OnStart (KSP 1.12)
targetPosition = targetExtension;
previousTargetPosition = targetPosition;
driveTargetPosition = targetPosition;
```

A piston loaded on its way gets an intermediate target at the end of its travel, and its motor pulls the moving part
there with all its force. The hinge and the rotation servo set theirs on the angle the moving part has:

```csharp
// ModuleRoboticServoHinge.OnPostStartJointInit (KSP 1.12); ModuleRoboticRotationServo sets driveTargetAngle the same way
previousTargetAngle = modelInitialAngle - currentTransformAngle();
driveTargetAngle = currentTransformAngle();
```

They do not jump: they start again from where they stand, towards their target, at their traverse speed. They only
lose the small lag the moving part had behind its intermediate target.

**While the vessel is on rails.** The second fault is the same for the three of them: `BaseServo.FixedUpdate` calls
`OnFixedUpdate` without checking whether the part is packed. While the vessel is on rails, the intermediate target
keeps moving towards the target; when the vessel comes off rails, the motor makes up at once for the distance between
the moving part and its intermediate target. How far that is depends on how long the vessel stayed on rails:

- **After a load**, the vessel stays on rails for a fraction of a second, until it is put in physics. The
  intermediate target only covers that much travel. And in stock KSP, the moving part of a servo is not held with the
  rest of the vessel during that time (the fault [Robotics Load Shift Fix](https://github.com/lhervier/KSP-Fix-RoboticsLoadShift)
  fixes): it can follow its target part of the way. A hinge or a rotation servo loaded while turning then makes up for
  a few degrees, at a few times its speed, or for nothing at all. For a piston, this changes nothing: its intermediate
  target is already at the end of its travel.
- **During a time warp above 4×**, the vessel stays on rails as long as the time warp lasts, every part frozen, the
  moving parts of the servos too. Here the piston, the hinge and the rotation servo are alike: whichever was moving
  when the time warp started, its intermediate target covers all the travel the time warp lasts, up to the whole
  remaining travel, while its moving part does not move. Back to normal time, the motor makes up for all of it at
  once: a piston shoots out or in, a hinge or a rotation servo swings round.

| | Intermediate target when the vessel comes off rails | What the motor makes up for |
|---|---|---|
| Piston, after a load | at the final target extension, from `OnStart` | the whole remaining travel |
| Hinge or rotation servo, after a load | the angle it had at the load, plus a fraction of a second of travel | a few degrees, or nothing |
| Piston, hinge or rotation servo, after a time warp | moved on for as long as the time warp lasted | up to the whole remaining travel |

This is why the checks below show a piston after a load, and a hinge and a rotation servo after a time warp: each is
the case where the fault is plain to see.

## Checking the culprit

KSP 1.12.5 with the Breaking Ground expansion and
[KSP Community Fixes](https://github.com/KSPModdingLibs/KSPCommunityFixes) 1.41.1. The checks are played by hand, on
Minmus, where a jolt is easy to see: the low gravity lets the motor lift the whole vessel. Copy the save into the
folder of a sandbox game and load it.

### Saving while a piston moves

[travel-snap-piston.sfs](diag/travel-snap-piston.sfs): a vessel landed on Minmus, at rest. An X200-16 fuel tank stands
on the ground; on it, a battery, a probe core and a 1P4 piston, standing up, retracted, its traverse speed set to
0.05 m/s; on the piston, a full FL-T400 fuel tank.

1. In the part action window of the 1P4 piston, set **Target extension** to **2.4**. The piston extends slowly, at
   0.05 m/s: it would take 48 seconds to reach the end.
2. After about 10 seconds, save the game: **Alt+F5** (quicksave as), or **F5**.
3. Load that save: from the pause menu (**Load…**), or **F9** for the quicksave.

| Without this mod | With this mod |
|---|---|
| <img src="imgs/load-stock.gif" width="400" alt="The piston, saved while extending, reloaded without this mod: it shoots out, the whole vessel leaves the ground and the surface speed on the navball rises"> | <img src="imgs/load-fixed.gif" width="400" alt="The same save, reloaded with this mod: the piston goes on extending slowly, the vessel stays on the ground"> |

*Steps 1 to 3; same save, same steps.*

- **Without this mod:** the piston rushes to the end of its travel in about two seconds, and the whole vessel jumps
  off the ground.
- **With this mod:** the piston goes on extending at 0.05 m/s, from where it was saved.

A save made without this mod does not hold the intermediate target: with this mod, step 3 on such a save still snaps
the piston. Make the save of step 2 with the mod installed.

### Time warp while a hinge turns

[travel-snap-hinge.sfs](diag/travel-snap-hinge.sfs): a vessel landed on Minmus, at rest. The same X200-16, battery and
probe core; on them, a G-11 hinge, straight, its traverse speed set to 20°/s; on the hinge, a full FL-T400 fuel tank.

1. In the part action window of the G-11 hinge, set **Target angle** to **60**. The hinge starts turning, at 20°/s.
2. At once, start a time warp at **5×** (press **.** once).
3. After a few seconds, go back to normal time (press **,**).

| Without this mod | With this mod |
|---|---|
| <img src="imgs/warp-stock.gif" width="400" alt="The hinge, put in time warp while turning, back to normal time without this mod: it swings to 60 degrees at once, the whole vessel is thrown off the ground and lands on its side"> | <img src="imgs/warp-fixed.gif" width="400" alt="The same, with this mod: the hinge stops during the time warp, then goes on turning slowly"> |

*Steps 1 to 3; same save, same steps.*

- **Without this mod:** the hinge was frozen during the time warp, but it swings to 60° at once when normal time comes
  back: the whole vessel is thrown off the ground, and can land on its side.
- **With this mod:** the hinge stopped during the time warp, and goes on turning at 20°/s when normal time comes back.

### Time warp while a rotation servo turns

[travel-snap-rotation.sfs](diag/travel-snap-rotation.sfs): a vessel landed on Minmus, at rest. The same X200-16,
battery and probe core; on them, an F-12 rotation servo, its traverse speed set to 20°/s; on the servo, a G-11 hinge
locked at 45°, and on the hinge a full FL-T400 fuel tank. The hinge only holds the tank to one side of the servo's
axis, so that turning the servo swings it round.

1. In the part action window of the F-12 rotation servo, set **Target angle** to **150**. The servo starts turning, at
   20°/s.
2. At once, start a time warp at **5×** (press **.** once).
3. After a few seconds, go back to normal time (press **,**).

| Without this mod | With this mod |
|---|---|
| <img src="imgs/rotation-stock.gif" width="400" alt="The rotation servo, put in time warp while turning, back to normal time without this mod: it swings the leaning tank round at once and the vessel tips, its base off the ground on one side"> | <img src="imgs/rotation-fixed.gif" width="400" alt="The same, with this mod: the rotation servo stops during the time warp, then goes on turning slowly"> |

*Steps 1 to 3; same save, same steps.*

- **Without this mod:** the servo was frozen during the time warp, but it swings the tank round at once when normal
  time comes back, and the vessel tips over on its base.
- **With this mod:** the servo stopped during the time warp, and goes on turning at 20°/s when normal time comes back.

At `Debug` (see [Settings](#settings)), `KSP.log` gets one line each time a loaded servo is given back its saved
intermediate target:

```
[KSPFixRoboticsTravelSnap] [DEBUG] piston.04 (…) of …: intermediate target 2.4 given back its saved 0.501
```

## The fix

Three patches, with their switch in [Settings](#settings), on by default.

- **The intermediate target is saved.** A postfix of `BaseServo.OnSave` writes `driveTarget`, the intermediate target
  of a piston, a hinge or a rotation servo, in the node of the servo's module, for a vessel that is loaded. A postfix
  of `BaseServo.OnLoad` reads it back.
- **It is given back when the servo starts.** A postfix of `BaseServo.OnStartBeforePartAttachJoint`, which runs after
  `OnStart` and `OnPostStartJointInit`, puts the saved value back, within the piston's travel. A locked servo keeps its
  lock angle, and a servo whose motor is off is left alone.
- **It stays still while the part is packed.** A prefix and a postfix of the `OnFixedUpdate` of the three servos set
  their traverse speed to zero for the time of the call, when the part is packed, and put it back. The intermediate
  target does not move, and the servo's joint still gets its target from it.

KSP ignores a value it does not know in a module's node: a save made with this mod loads without it, with the stock
behaviour, and a save made without it loads with it, with only the third patch at work.

**Why not restart the intermediate target from the moving part, as the hinge and the rotation servo do.** The moving
part lags behind the intermediate target, by what its load bends the motor and by what its speed adds. Restarting from
the moving part drops that lag: the motor lets go of the load for a moment, and the part sags before it moves on.

**Why not skip `OnFixedUpdate` while the part is packed.** The same call sets the target of the servo's joint, for the
three of them: without it, a packed servo's joint would keep the target it had when the part was created.

With [Robotics Load Shift Fix](https://github.com/lhervier/KSP-Fix-RoboticsLoadShift), which keeps the moving part
of a robotic part still while its vessel is on rails after a load, a servo resumes exactly where it was saved. Without
it, this mod works as well: the moving part may drift a little towards its target while the vessel loads.

## Checked

Played by hand, in the install and with the saves of [Checking the culprit](#checking-the-culprit), with this mod and
without it.

- **A piston in time warp.** [travel-snap-piston.sfs](diag/travel-snap-piston.sfs): set **Target extension** to
  **2.4**, start a time warp at **5×** at once, go back to normal time after a few seconds. Without this mod, the
  piston was frozen during the time warp, and its rod shoots out at many times its traverse speed when normal time
  comes back, to catch up with all the travel its intermediate target covered meanwhile; the longer the time warp, the
  farther. With this mod, it stops during the time warp, and goes on extending at 0.05 m/s.
- **A servo already moving at full speed when the time warp starts.**
  [travel-snap-hinge.sfs](diag/travel-snap-hinge.sfs): set **Target angle** to **60**, wait a second or two, start a
  time warp at **5×**, go back to normal time after a few seconds. With this mod, the hinge stops during the time warp,
  and goes on turning at 20°/s at once when normal time comes back, without a jolt.
- **A locked servo, saved and loaded.** [travel-snap-rotation.sfs](diag/travel-snap-rotation.sfs), whose G-11 hinge
  is locked at 45°: save the game and load it. With this mod, the hinge stays locked at 45°: a locked servo keeps its
  lock angle, and the mod does not give it back an intermediate target.
- **A robotic controller (KAL-1000) playing a sequence.** [travel-snap-kal.sfs](diag/travel-snap-kal.sfs): the
  vessel of [Saving while a piston moves](#saving-while-a-piston-moves), its piston's traverse speed set to 0.5 m/s,
  with a KAL-1000 whose only track drives the piston's **Target extension** from 0 to 2.4 over a sequence of 24 seconds.
  Open the KAL-1000 editor from its part action window and play the sequence; after a few seconds, save the game and
  load it, or start a time warp at **5×** and go back to normal time. The controller keeps playing while the vessel is
  still frozen, a fraction of a second after a load or after the time warp. Without this mod, the piston's
  intermediate target follows it meanwhile, and the motor catches up at once, at full force: the vessel jolts. With
  this mod, the intermediate target waits, then the piston catches up with the sequence at its own traverse speed, and
  follows it again; the vessel barely moves.
- **A servo whose motor is off, saved and loaded.** [travel-snap-hinge.sfs](diag/travel-snap-hinge.sfs): set
  **Target angle** to **60**, and after a second, turn the hinge's **Motor** off in its part action window; save the
  game and load it. With this mod, as without it: the motor stays off, and the mod leaves the hinge alone. On both, the
  hinge held its load before the save and gives way under it after the load, a stock behaviour of its own. A piston
  cannot be checked this way: on stock, the motor of a piston turned off from its part action window starts again by
  itself.

## Install

Copy the `GameData\KSPFixRoboticsTravelSnap` folder into the `GameData` folder of KSP. It needs
[Harmony](https://github.com/KSPModdingLibs/HarmonyKSP), as KSP Community Fixes does. It only acts on the pistons,
hinges and rotation servos of the Breaking Ground expansion.

## Settings

`GameData\KSPFixRoboticsTravelSnap\PluginData\settings.cfg` is read once, when KSP starts:

```
// Saves the intermediate target a piston, hinge or rotation servo moves through on its way to its setpoint, gives it
// back when the vessel is loaded, and keeps it still while the vessel loads.
keepDriveTarget = True

// How much the mod writes to KSP.log: Error, Warning, Info or Debug.
logLevel = Info
```

- With `keepDriveTarget = False`, nothing is patched: the servos behave as on stock.
- At `Debug`, the mod writes one line each time a loaded servo is given back its saved intermediate target.

## Build

Set `KSPDIR` to the folder of a KSP install with Harmony in its `GameData`, then run `build.bat`: it
compiles `GameData\KSPFixRoboticsTravelSnap\KSPFixRoboticsTravelSnap.dll`. Installing is up to you.

## License

[MIT](LICENSE).
