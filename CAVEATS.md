# Caveats

Pitfalls found while developing Town of Us: Mira - AmonRa Edition. Read this before writing code. When you hit a new
one, add a short entry: symptom, cause, what to do. Notes about a single feature belong in its code (doc comments).

## IL2CPP and injected roles

- **Never call `base.Method()` in a role's override of an IL2CPP method** (e.g. `base.SpawnTaskHeader`, `base.CanUse`).
  The call dispatches back to the override: endless recursion, and the game closes without any log entry. Use
  `RoleBehaviourStubs.X(this, ...)` (MiraAPI) or write the code yourself. `base` in plain C# classes (buttons,
  `MeetingActionButton`) is fine.
- Roles are injected MonoBehaviours: `public sealed class XRole(IntPtr cppPtr) : CrewmateRole(cppPtr), ...`.
- Members of IL2CPP types that use managed-only types (`List<>`, `Dictionary<>`, `System.Text.StringBuilder`, managed
  delegates, interfaces with default implementations) need `[HideFromIl2Cpp]`.
- Don't mix `Il2CppSystem.*` and `System.*` types without a reason.
- IL2CPP lists don't fully support LINQ: use `.ToArray()` or a loop.
- Coroutines: `Reactor.Utilities.Coroutines.Start(IEnumerator)`. `WaitUntil` needs
  `DelegateSupport.ConvertDelegate<Il2CppSystem.Func<bool>>(...)`.

## Networking (Reactor RPC)

- State changed by an ability must go through an RPC (`[MethodRpc((uint)TownOfUsRpc.X)]`), otherwise it changes only
  locally. Handlers check `LobbyBehaviour.Instance` and call `MiscUtils.RunAnticheatWarning`.
- Append new `TownOfUsRpc` values at the end (the id is the position). When two branches both append, keep both entries:
  everyone runs the same build after the merge anyway.
- **A new default of an option doesn't reach players who have it saved:** MiraAPI keeps option values in the BepInEx
  config under (group type full name, C# property name), and a saved value wins over the default. To give everyone the
  new default, rename the property; the locale key can stay (`InsiderOptions.TasksCountForCrew`, was `TasksHelpCrew`).
- **Never read an attribute option (`[ModdedToggleOption] public bool X { get; set; } = ...`) directly in a
  `[MethodRpc]` body.** Reactor compiles a copy of the RPC body when the plugin loads, before MiraAPI patches the option
  getters, so the trivial getter gets inlined and the RPC always sees the initializer value (the Rigger's lethal traps
  were always off). Move the body into a `[MethodImpl(MethodImplOptions.NoInlining)]` method (in an IL2CPP role also
  `[HideFromIl2Cpp]`). Option objects (`ModdedNumberOption.Value`) and normal code (buttons, events, coroutines) are fine.
- Kills: `RpcCustomMurder` / `RpcSpecialMurder`, not the vanilla `MurderPlayer`.
- The host decides every kill when its request arrives (`MeetingCheck.OutsideMeeting` is checked against the host's
  `MeetingHud.Instance`) and every client runs `CustomMurder` on the host's confirm. Vanilla creates the meeting screen
  on the host at once when it accepts a report (`HudManager.OpenMeetingRoom`, then `RpcStartMeeting`), so a kill request
  a few ms later is cancelled for everyone. `AreMeetingHold` holds that start for a moment (host option).
- Clients build the meeting's dead/alive list from their own game data when the `MeetingHud` spawn arrives
  (`PlayerVoteArea.AmDead` isn't synced, only `VotedForId` and `DidReport`). A death after that must update the vote
  area itself (TOU's `HandleMeetingMurder` in `AfterMurderEvent` does it).
- `AfterMurderEvent` comes after the kill animation (`CoPerformCustomKill` yields before it), so a check of
  `MeetingHud.Instance` there gives different results on different clients when a meeting starts meanwhile. For
  anything that changes the game for everyone use `AreKillSync.StartedInMeeting(target)` (recorded when `CustomMurder`
  starts, which is the same on every client).
- A coroutine loop started in a game (`while (things.Count > 0)`) keeps running after the game ends if nothing cleared
  its list: in the lobby `PlayerControl.LocalPlayer.Data.Role` is null. Also stop on `!ShipStatus.Instance`, and reset a
  "loop running" flag in a `finally`, or one exception keeps the loop from ever starting again (the Rigger's sparks).
- Kills of a dead killer: the host doesn't check it by itself; `AreKillSync` cancels `OutsideMeeting` kills whose
  source is dead (two killers striking each other both died before).
- What other clients see: `CompleteTaskEvent`, `AfterMurderEvent`, most `TouAbilityEvent`s, `inVent` and the position.
  `EnterVentEvent` fires only for the player who enters (patch on `RpcEnterVent`). Task steps and who started a sabotage
  are not sent at all.
- Task steps exist only on the task owner's client. To complete a task for another player, let the owner's client send
  it (`owner.RpcCompleteTask(id)`, like the Taskmaster).
- `RpcCompleteTask` marks the task done in the game data (task bar, win check) but leaves the task's own steps: also set
  `task.taskStep = task.MaxStep` and call `UpdateArrowAndLocation()`, or the task list shows it unfinished again later.

## MiraAPI

- **`AddModifier` is deferred too:** the new modifier waits in `_toAdd` until the component's next update, which calls
  `OnActivate`. Until then `HasModifier<T>()` and `ModifierUtils.GetActiveModifiers<T>()` don't see it, so a check right
  after adding (or a second request in the same frame) misses it. Use
  `player.GetModifierComponent().HasModifier<T>(true)` to include pending ones (see `GluttonSystem.IsSwallowed`).
- **`RemoveModifier` is deferred:** it only queues the modifier (`_toRemove`), so removing while iterating
  `GetModifiers` is safe, but `HasModifier` still sees it until the component's next update. Remove-then-add of the same
  **unique** type (`Unique` is true by default) in one frame fails: the add finds the old one and logs `Player already has
  modifier with id N!`, then the old one goes, so the player ends up with none. Change the existing modifier instead
  (`TryGetModifier`, then set its fields or `ResetTimer()` + `StartTimer()`), or override `Unique => false` when
  several are fine.
- A role with `IsDead => true` (ghost roles) gets `HideSettings = true` by default in `CustomRoleConfiguration`: no row
  in the lobby settings or the search. Set `HideSettings = false` (Haunter, Spectre do).
- Every abstract base class (role, button, modifier, options) needs `[MiraIgnore]`: the reflection scan doesn't skip
  abstract types in plugins.
- **AmonRa role names** (`IAmonRaContent`): write their en_US texts with the English name ("The Chairman ..."). With
  the local setting on (default), `AreMammonNames` (postfix on `MiraLocaleManager.Get`) swaps every English name of an
  AmonRa role in those roles' texts for the Polish one in any language but Polish. A new AmonRa role needs its IdPart
  in `AreMammonNames`. A text of another feature that names an AmonRa role (e.g. a role exclusion option) is swapped
  only when its key is in `AreMammonNames.ExtraTextKeys`; write it with the English name too, never the Polish one.
- **The game's TMP fonts have no Polish letters** (ą ć ę ł ń ś ź ż; ó is there): all static ones (Barlow, Brook,
  VCR, ...) lack them and `TMP_Settings.fallbackFontAssets` is empty, so outside the Polish game language they show as
  boxes. `ArePolishLetters` adds a dynamic font made from the game's Barlow-Bold source file to the global fallbacks
  (checked 2026-11-28 on the English game). Polish text in other languages needs nothing more; a new script (e.g.
  Cyrillic) would need its own check.
- **Locale placeholders:** when loading the XML, `MiraLocaleManager` turns every `[` into `<` and every `]` into `>`.
  Write `[player]` in the XML and replace `"<player>"` in code. Replacing `"[player]"` does nothing and players see
  `<player>`.
- Event handlers run from the lowest `[RegisterEvent(priority)]` to the highest. `Cancel()` doesn't stop the later
  handlers: they all run, and whether the cancel counts is up to the code that fired the event.
- **`var x = options.SomeOption;` keeps the option object** (`ModdedNumberOption`, `ModdedToggleOption`), not the value.
  Comparisons and arithmetic convert it, but passed as `object` it stays the option: `AddModifier<T>(params object[])`
  then finds no constructor (`Could not find a constructor for type ...`) and the modifier is never added. Use `.Value`
  (upstream's Barkeeper roleblock broke this way).
- **Enum options with custom value names (MiraAPI 0.6.2+):** the old constructors without `allowedValues` are
  `[Obsolete(error: true)]`, so `[ModdedEnumOption<T>("Title", ["A", "B"])]` and `new("Title", T.X, ["A", "B"])` no
  longer compile. Write `[ModdedEnumOption<T>("Title", "", null, ["A", "B"])]` and
  `new("Title", T.X, string.Empty, null, ["A", "B"])` (like upstream; `allowedValues` limits the values the option offers).
- **Changing votes in `ProcessVotesEvent`** (host only): MiraAPI recomputes the ejection from the changed votes only
  when no handler set `ExiledPlayer`. The Tiebreaker (on a tie) and the hidden Knighted votes (Monarch option) set it
  at priority 0, the Swapper at 10. A handler that adds, removes or moves votes must run before them (negative
  priority): the Ventriloquist's vote steal is at -20, the Auditor's freeze at -10.
- **`VotesRemaining` at counting time** says nothing about whether a player could vote: when the voting time runs out,
  the host's `MeetingHudPatches.ForceSkipPatch` sets it to 0 for everyone, so a player who didn't vote looks like one
  who can't. A prosecution also sets it to 0 (and clears every vote) in `CheckForEndVotingEvent`. To tell a
  prosecution apart, check the Prosecutor's state (`VentriloquistVote.IsProsecution`).
- `MeetingActionButton` visibility (`Enabled()`) is decided once, when the buttons are created at the meeting start.
- `TargetedMeetingButton` in the vote popup (`VoteAreaSelectPatch`): `x = 1.3 - 0.65 * i` over every active
  `PassiveButton`, including hidden buttons of other roles (renderer off, object active). At Skip Vote the third slot
  lands on the Skip button itself. The button is cloned from the player popup's `ConfirmButton`, whose highlight uses
  `maskInteraction = VisibleInsideMask`. Outside the player list mask (Skip Vote) set it to `None`. See
  `GamblerVotePopupPatch`.
- Meeting buttons cloned by hand from `CancelButton` with a sprite from a PNG were clickable but invisible. Use MiraAPI's
  meeting buttons.
- Rarely, MiraAPI's `HudManagerPatches.StartPostfix` throws `KeyNotFoundException: 'ActionButton'` when joining a game.
  The later `HudManager.Start` postfixes don't run (no TOU `HudManagerHelper`), and the log fills with
  `SabotagePatches.RefreshPostfix` NullReferenceExceptions every frame. Not caused by our code: restart that game.
- **Lobby settings menu layout:** the Game, Modifiers and custom tabs are laid out every frame by the internal
  `GameOptionsMenuPatch.UpdateGroup` (patch it by name, `AbstractOptionGroup.Header`/`Ready` are internal). The Roles
  tab is laid out once, when it is built (`CoQuotaTabPatch`), so anything that hides rows there has to move them
  itself. MiraAPI skips the vanilla `RolesSettingsMenu.Update` with a prefix; a Harmony postfix still runs. See
  `AreSettingsSearch`.
- **A mouse click on a console calls `Use` without `CanUse`** (`PlayerCanUseEvent` only stops the Use button and
  the key). Block clicks with a prefix on `Console.Use` / `SystemConsole.Use` too (TOU: `UseButtonPatch`, ours:
  `ComfyConsoleClickPatch`).
- **Two tasks of one type on one player** (own task + a copy from the Comfy or the Workaholic): the map keeps its task
  markers by task type (`MapTaskOverlay.data` is keyed by a string, one set per type) and a console opens the first
  matching task. Don't hand a player a copy of a type they still have.
- The meeting intro lists the bodies found on the map as "DEAD"; they are collected right after
  `PlayerControl.StartMeeting`, before `MeetingHud.Start`. A body that must not show up (the Possum's fake one) has to
  be gone, or inactive, by then (`Object.Destroy` waits for the end of the frame).
- In Freeplay with several players, TOU's "Set Modifiers" toggled the modifier only in the host's game
  (`MultiplayerFreeplayRequestRpc.HandleToggleModifier`); ARE sends MiraAPI's `RpcAddModifier` / `RpcRemoveModifier`.
- MiraAPI tints every `SpriteRenderer` of an option row with the group color right after `CreateOption`. A sprite
  added in a `CreateOption` postfix gets tinted too; add it in a `NumberOption.Initialize` postfix (called after the
  tint). See `AreModifierOptionIcons`.
- A `TextBoxTMP` (cloned from the chat field) loses the focus when buttons near it turn on or off, e.g. when a
  search changes the list. Give the focus back until the player clicks elsewhere (MiraAPI does the same in
  `CustomPaginableMenu.CoRestoreFocus`; see `AreSettingsSearch.HandleKeyboard`). Ctrl shortcuts didn't work in it
  (owner's test); our Ctrl+V checks the result one frame later in case the game pastes too.

## Game internals

- **A player's body sprites aren't under `cosmetics`:** they are in the child `BodyForms` (index 2); `cosmetics` holds
  the hat, visor, name and so on. Town of Us sets a player's size on the root (`player.transform.localScale` =
  appearance `Size`, 0.7 by default). To move, spin or shrink a whole player, change the root transform, and only while
  its movement and sync are off (`KillAnimation.SetMovement(player, false)`), setting `MyPhysics.body.position` too, or
  physics and the network move it back. See `GluttonSystem.CoSwallowAnimation`.
- **Don't call `NetTransform.SnapTo` every frame:** each call raises that client's movement sequence id, so after many
  local snaps the clients disagree with the owner and drop its movement. Keep a frozen player in place with the
  transform and `MyPhysics.body.position`, then snap once on every client when it may move again (as the Transporter
  does). See `GluttonSwallowedModifier`.
- `PlayerControl.myTasks` also holds list headers (`ImportantTextTask`, e.g. the impostor's "Fake Tasks:" header that
  stays after a role change) with **id 0**. When looking up a task by id, match only `NormalPlayerTask`. Vanilla
  `CompleteTask(idx)` takes the first task with that id: the game data ends up right, but the real task object can stay
  "not done".
- **On a client that isn't the host, `NetworkedPlayerInfo.Tasks[i].TypeId` is not the real task type** (it was 0 for
  every task, so `ShipStatus.GetTaskById` always gave the first common task). `Id` and `Complete` are synced. Take task
  types from the task objects (`player.myTasks`, which every client has for every player).
- Freeplay dummies have no tasks.
- Tasks that use up objects on the map (towels, records, Airship guns, Fungle vegetables, ore and shells) can't be undone
  or done twice on one client: the objects are gone once the task is done.
- Win conditions aren't checked during `ExileController` (`LogicGameFlowPatches`), and `NeutralRoleWinCondition` beats
  the crew, so a neutral win ends the game right after the ejection animation.
- Kill cooldown: `PlayerControl.GetKillCooldown()` (Underdog and the map difference included). Change it with
  `SetKillTimer` in `AfterMurderEvent` and `RoundStartEvent`, like `UnderdogEvents`.
- Abilities with a player target: `TownOfUsRoleButton<TRole, PlayerControl>`. The click goes through
  `MiraButtonClickEvent`, so the Veteran, Plaguebearer, Lookout etc. work on their own. Don't bypass it.
- Taskmaster and Immovable are disabled on Airship (map 4) and Submerged (map 6, a separate mod; Fungle is 5): both maps
  make players pick a spawn point at every round start.
- The settings menu outside the lobby: vanilla `GameSettingMenu.Update` closes it at once (our prefix returns false for
  our menu). Keep the clone's name: `OnEnable` registers an overlay in `ControllerManager` by object name, and a leftover
  overlay blocks the HUD and movement. UI errors go to Unity's `Player.log`, not to BepInEx's `LogOutput.log`.
- TOU's `FakePlayer` (and `StonedPlayer`) takes the skin off the player it copies, and sets their
  `DefaultOutfit.SkinId` to `skin_None` too (fine for a statue of a dead player). Copying a living player means
  putting both back right after (`FabulistSystem.Create`).
- **A `CustomPlayerMenu` callback runs while the menu is still closing**: `Minigame.Instance` is set, so
  `PlayerControl.CanMove` is false and a `TownOfUsButton.CanClick()` there is false too. Check what you need by hand
  (Mirrorcaster, `StreamSniperWatchButton`).
- **Buttons for ghosts:** `UsableInDeath => true` isn't enough, `TownOfUsButton.SetActive` also hides the buttons of dead
  players. Override `SetActive` (`CryptidAppearButton`, `BlameShifterButton`). A ghost role given mid-round must show
  its button itself (`SetActive` in `Initialize`).
- **Ghost roles come two ways:** from the ghost role pool right at death (`RoleManagerPatches.GhostRoleSetup` /
  `TryAssignSpecialGhostRoles`, one per role per game; Cryptid) or after a meeting from
  `IBasicGhostRole.GetAvailableGhosts` with `ApplyImmediatelyAfterDeath => false` (Haunter, Spectre, Blame Shifter).
  A MiraAPI ghost role needs `IsDead => true` and its own "Haunt" (`NeutralGhostRole` and Town of Polus' ghosts show how).
  The Spectre and the Blame Shifter skip players with an `AllianceGameModifier` (Lovers, Rivals...) or one ghost role
  already (`BasicGhostModifier`): test them with those modifiers off.
- **A player's body sprites are not under `cosmetics`** (the hat, visor, skin and name texts are). To hide a whole player
  from a camera, take the renderers under `player.gameObject`, but leave the local player's `lightSource` and
  `TargetFlashlight` (the shadow camera draws them) and the player object's own layer (the game sets it for ghosts and it
  decides collisions). See `StreamerSystem.Hide`. A layer also decides the collisions of every collider on that
  object (the pet has one), and an unused layer collides with everything: copy the original layer's collisions to it
  (`Physics2D.IgnoreLayerCollision`, `StreamerSystem.MatchCollisions`).
- **`Object.Instantiate(Camera.main)` copies the whole HUD**, which lives under the main camera: every copied component
  runs `Awake`, and singletons set there point to the copy, which is then destroyed (MiraAPI's
  `ModifierDisplayComponent.Instance`, TOU's `HudManagerHelper.Instance`). Seen in a log (2026-11-27, upstream
  Parasite): `HudManagerHelper.Awake` on `Hud` under `Main Camera(Clone)`, then its `OnDestroy` while still
  `Instance`; after that `AfterMurderEventHandler` throws on `Instance.VentButtonDisabledSprite` (null on the copy),
  and a `DeathTimer` raised on the copy never counts down, which blocks the game end on the host. Reproduced on
  upstream 2026-11-28 (3 windows: Parasite host takes over, a Vampire kills the Parasite, two Vampires stay alive
  with `WinConditionMet` true and `DeathTimer` 1.00 forever); upstream merged the camera fix (PR #286). Only some
  deaths raise `DeathTimer`: `PlayerDeathEventHandler` adds 1 only while the stored state is still Alive, and the
  `CustomTouMurderRpcs` paths (e.g. the Parasite's end-of-control kill) set it to Dead before `Die`, while
  `RpcCustomMurder` (ordinary kill buttons) does not. A test of the game end needs the latter. For a plain camera
  use `new GameObject(...).AddComponent<Camera>()` + `CopyFrom(Camera.main)` (the ARE Parasite); to copy what's
  under the camera too, copy it under an inactive parent and `DestroyImmediate` its children before it becomes active
  (`StreamSniperSystem.CopyCamera`). `HudManagerHelper.Awake` (ARE) keeps the first live instance.
- **A meeting without a body uses up one of the caller's emergency meetings**: vanilla `CoStartMeeting(null)` lowers
  `RemainingEmergencies` on every client, also for an ability's `RpcStartMeeting(null)`. An ability that is not meant
  to use it up gives it back after the meeting (`ChairmanSystem.RefundBoardMeeting`).

## Assets

- TOU role and modifier icons are 1.44 × 1.44 units (144 px at PPU 100). Our 128 px icons load with
  `AreAssets.RoleIconPpu` (128 / 1.44). Ability buttons are about 1.0–1.2 units, the vote popup button 0.82 × 0.86.

## Build and tools

- Sonar S3398: a private method called only from a nested class (e.g. a Harmony `UpdatePatch` inside a system class)
  is a warning. Make it public, or call it from the outer class, instead of moving a chain of helpers into the patch.

- With `-p:AmongUs=<game folder>` always add `-p:BuildAllPlatforms=false`, otherwise the Android and iOS DLLs land in
  `plugins` too (three plugins with one GUID).
- The `Copy` target creates symlinks when Windows developer mode is on. A running game locks the DLLs: close it before
  building.
- The first build downloads the game libraries and can fail with `IOException ... being used by another process`. Build
  again.
- BepInEx with the doorstop as `winhttp.dll` crashed at the first start on some Windows 11 builds
  (`AccessViolationException` in `WinHttpOpen`). `version.dll` works, and the release package uses it. The updater sets
  `UseProxy = false` to stay away from WinHttp.
- After a DLL swap, BepInEx rebuilds its type cache and keeps plugin dependencies open (`TypeLoader.CecilResolver`). The
  updater disposes it before replacing files (`AreUpdater`).
- Working tree files have CRLF line endings (`autocrlf=true`). In perl patterns use `\r?\n`. After any scripted edit check
  `git diff --stat`: a whole-file diff means mixed line endings.
- Windows PowerShell 5.1 reads files without a BOM as ANSI. Save `.ps1` scripts with non-ASCII characters as UTF-8 with
  BOM, and read text files with `-Encoding UTF8`. `Set-Content -Encoding UTF8` in 5.1 writes a BOM: don't use it on
  source files (it shows up as a change of the first line).
- In PowerShell, a negative number passed to a script function without parentheses (`RoundedRect -40 -12 18 40 7`) is
  parsed as a parameter name, and the drawing silently goes wrong. Write `RoundedRect (-40) (-12) 18 40 7`.

## Testing

- Among Us won't start twice from one folder (`forceSingleInstance` in `globalgamemanagers`). For a second window use a
  copy of the game folder with that flag patched to 0 (one byte; redo it after a game update). The copy's plugins can be
  symlinks to the same build. Start the original first, play over "Local".
- With 2 players vents are disabled (`Game Mechanics → Max Players Alive When Vents Disable`, default 2).
- The host option "Freeplay Mode" keeps the game going and enables the Freeplay buttons: "Set Roles" works on any player.
  Town of Us only stops `LogicGameFlowNormal.CheckEndCriteria` there; calling a meeting also runs the game's own
  `GameManager.CheckTaskCompletion`, which ended the game by tasks once all were done (ARE blocks it:
  `AreFreeplayTaskEndPatch`).
- Options changed during a game (ARE's Freeplay settings menu) do reach the other players. MiraAPI then refreshes the
  lobby's `LobbyInfoPane`, which threw outside the lobby after the values were set (ARE skips it there).
- Titles and limits computed from options (e.g. the Chairman's ranks) change at once when an option is changed during a
  Freeplay game.
- Without Steam running, the game is in offline mode and stutters every ~2 s.
