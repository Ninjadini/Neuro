# Neuro in Unity

Package `com.ninjadini.neuro-unity`, Unity 2022.2+. Two assemblies: `Ninjadini.Neuro` (pure C#,
runtime) and `Ninjadini.Neuro.Unity` (runtime + editor integration).

## Authoring config data

`Tools > Neuro > ❖ Editor` (or `Window > ❖ Neuro Editor`) lists every root `IReferencable` type and lets
you add, edit, duplicate and delete items. Each item is one JSON file on disk.

Files live under the project's `NeuroData/` folder by default, configurable in
`Project Settings > Ninjadini ❖ Neuro`. The layout is
`NeuroData/<globalTypeId>-<TypeName>/<refId>-<ref_name>.json`, e.g. `NeuroData/1-Troop/4zbc-goblin.json`.
`⊙ File` in the editor reveals the file for the selected item.

Edits made in the editor - field changes, RefName and RefId changes, add, clone, delete - go on Unity's
undo stack, so Ctrl+Z / Ctrl+Y and `Edit > Undo` work on them and are saved to disk like any other edit
(`Undo Redo Enabled` in project settings, default on). Implemented in `NeuroEditorUndoRedos`: one hidden
ScriptableObject whose serialized state is a json snapshot of the one item that changed, registered with
`Undo.RegisterCompleteObjectUndo`; `Undo.undoRedoPerformed` writes whichever state lands back into the
data via `NeuroEditorDataProvider.ApplyJson` / `AddAtPath` / `Delete`. Only edits that go through the
editor are recorded - a script calling `SaveData` is not - so a custom drawer that changes an item
without the editor's own value-changed path should call `NeuroEditorUndoRedos.RecordChange(dataFile,
"Edit")` after the change.

Other menu items:

| Menu | Does |
|---|---|
| `Tools > Neuro > Content Debugger` | Inspect/round-trip arbitrary neuro data, including runtime saves. |
| `Tools > Neuro > Type Mapping Debugger` | Shows every registered type, its global id and subtype tags. The only view spanning all assemblies - the compile-time tag reports cover one assembly each. |
| `Tools > Neuro > Reload` / `Reload + Read all data` | Re-read the JSON files after external edits. |
| `Tools > Neuro > Migrate Renamed Field...` | Moves a value from an old json field name onto the renamed one - see below. |
| `Tools > Neuro > Migrate RefIds to base36...` | One-time migration for pre-base36 data. |

Also under that menu: `Save Data To Resources` / `Save Resources data as JSON` (bake and dump the binary
blob builds use) and `Bake AutoTypesRegister Script` (static type registry, skips assembly scanning).

## Data files changing on disk

Data paths are watched, so edits made outside the editor are picked up. With `Auto Reload Changed Data
Files` on (project settings, the default), a changed file is re-read into the object already loaded, so
anything holding the item sees the new values rather than a stale copy.

Changes that need a full `Reload()` instead - a file added, deleted or renamed, or the setting being off -
stay pending in `HasPendingFileChanges`, and entering play mode reloads everything. Subscribe to
`NeuroEditorDataProvider.DataFileReloaded` if your editor UI has to redraw when an item is re-read.

## RefIds are base36 in files and JSON

A `RefId` is always a `uint` in memory and in binary. In **file names and JSON** it is spelled in base36
(`0-9a-z`). Binary writes it as a varint: under 128 is 1 byte, under 16384 is 2, a 4 char id is 3.

### How a new item's id is picked

`NeuroEditorDataProvider.FindNextId(type)` picks it, by the project setting `RefIdGeneration`
(Project Settings > Ninjadini ❖ Neuro), which each type can override with `RefIdGeneration` in its type
settings (the ▼ beside the type in the Neuro editor;
`NeuroUnityEditorSettings.GetRefIdGeneration(type)` resolves the two):

- `Random` (the default): a random id in `NeuroRefId.GeneratedMinValue`..`GeneratedMaxValue`
  (46656..1679615), always exactly 4 chars and 3 bytes. Branches adding items at once almost never collide.
- `LowestFree`: the lowest id from 1 up that is neither in use nor retired - it fills gaps - so ids stay at
  1-2 bytes. Worth it for a type that saves hold many of.
- `AfterHighest`: one past the highest id the type has in use or retired, so ids run in the order items were
  added and a gap is never filled. Ids in the random range (`GeneratedMinValue` up) are not counted, or one
  old random id would put every new one at 3 bytes.

With either of the last two, two branches adding the same type at once get the same id. The per-type
override's values are Default / ForceLowestFree / ForceRandom / ForceAfterHighest.

Neither mode ever picks a **retired** id. Each type's settings hold `RetiredRefIds` (base36, space
separated, in `ProjectSettings/NeuroSettings.asset`): the ids its items once had. `Delete()` retires the
item's id, `ChangeRefId()` retires the old id, and putting an id back by hand (`Add(obj, customRefId)`,
`AddAtPath`, a change to it, undo) takes it off the list. That is what keeps a save or a hard-coded id that
still holds a removed item from silently turning into the next new one. `GetRetiredRefIds(type)` /
`SetRefIdRetired(type, id, retired)` on `NeuroUnityEditorSettings` read and edit it; a deletion made
outside the editor (git, a script deleting the file) is not seen, so retire it by hand. Undoing a create
retires the id too - one wasted slot, never a reuse. Code that adds items should pass no id and let
`FindNextId` choose, rather than working out its own "next" id.

File names and JSON ref values print the id and the RefName together (`4zbc-my_item.json`,
`"myItem": "4zbc:my_item"`); only the id resolves, everything after the `-` / `:` is ignored on load.

Watch out: `20` in a file name is base36, so it is the number **72**, not 20. Every id has exactly one
spelling. Hover the `RefId` field in the editor to see the plain number, or turn on
`Show Raw Ref Id Numbers` in project settings to see `1v83 (87123)` everywhere. Conversions:
`NeuroRefId.ToString(id)`, `NeuroRefId.Parse(chars)`, `NeuroRefId.TryParse(...)`.

**Changing an item's RefId:** type the new id into the editor's `RefId` field. Neuro checks the id is
free, repoints every `Reference<>` in the data, renames the file and saves everything it touched. Undo
moves the id back and repoints the other items again.

The RefId box in `NeuroEditorItemElement` is the one path that moves an id (`TryChangeRefId`). If a custom
drawer writes `RefId` on the drawn object directly, the item element notices on the next value change,
puts the old id back and routes the request through that same confirm-and-rename flow, so the table,
the file name and undo never disagree with the object. `NeuroObjectInspector` itself has no id guard.

The confirmation offers `Change & update assets` as well as `Change data only`. The asset sweep walks
every prefab, ScriptableObject and scene under `Assets/` for `Reference<>` fields holding the old id and
repoints those too, saving what it changed. It runs after the data change is committed, is **not**
undoable, and skips scenes in play mode or when the open scenes have unsaved changes the user declines to
save - whatever it skipped is reported. Ids stored anywhere else (save games, hard-coded constants) are
still on you.

```csharp
// the same sweep on its own, e.g. from a migration script
NeuroAssetRefIdRewriter.Rewrite(typeof(Troop), oldRefId, newRefId, includeScenes: true, dryRun: false);
// -> Result { Matches, ChangedFiles, Problems }
```

## Renaming a [Neuro] field

JSON is keyed by field name and binary by tag, so renaming a `[Neuro]` field costs nothing in binary but
leaves every NeuroData json holding the old key - an unknown field the reader drops. `Tools > Neuro >
Migrate Renamed Field...` renames the key in the data instead. Pick the class, pick the field's new name
from its `[Neuro]` fields, type what it used to be called, `Preview`, then `Migrate`.

Only the key is rewritten, at its exact character range, so formatting and field order in the file are
untouched. The files are walked with the C# types alongside them - each json object knows its type,
`-subType` included - so the rename is scoped to that one class and a same-named field on another class is
left alone. An object that already has the new name is skipped rather than ending up with both, and every
file is checked to still read back before it is written.

```csharp
new NeuroJsonFieldRenamer().Rename(typeof(TowerAttack), "Damage", "Dmg", dryRun: false);
// -> Result { Renamed, Skipped, Problems, ChangedFiles }, each match carrying the json path it was found at
```

`NeuroJsonFieldRenamer.GetNeuroFields(type)` lists a type's `[Neuro]` fields, base classes' included.

## Runtime access

```csharp
NeuroDataProvider.SharedReferences                  // the NeuroReferences root
NeuroDataProvider.GetSharedTable<Troop>()           // NeuroReferenceTable<Troop>
NeuroDataProvider.GetSharedTable<Troop>(42u)        // item by RefId
NeuroDataProvider.GetSharedTable<Troop>("goblin")   // item by RefName
NeuroDataProvider.GetSharedSingleton<GameSettings>()
NeuroDataProvider.GetShared(someReference)
```

Table API: `Get(uint)`, `Get(string)`, `SelectAll()`, `GetIds()`, `GetDictionary()`,
`GetNameToIdMap()`, `Count`, `IsLoaded(id)`, `IsAllLoaded()`. Items load lazily per id; `SelectAll()`
forces the lot.

In the editor, data is read from the JSON files. In builds it comes from the baked
`Resources/NeuroData.bytes` (path and whether to bake are project settings).
`NeuroDataProvider.Shared.LoadFromResAsync()` preloads it - the resource load is async and the
decompress+parse runs on a background thread; poll `NeuroDataProvider.Shared.LoadingAsync` for progress.

`Reference<T>` fields on a `MonoBehaviour` or `ScriptableObject` serialise and draw with a searchable
dropdown, so you can link config from scenes and prefabs.

## Saving player progress

```csharp
public class MyGameLogic : MonoBehaviour
{
    [SerializeField] LocalNeuroContinuousSave _gameSave;   // component on the same GameObject

    MySaveData Data => _gameSave.GetData<MySaveData>();    // creates it on first call
    void OnCoinEarned() { Data.Coins++; _gameSave.DelayedSave(2f); }
}
```

`LocalNeuroContinuousSave`: `GetData<T>()`, `SetData<T>()`, `Save()`, `DelayedSave(seconds)`,
`FileExists()`, `SetSaveFileName(name)`, `SetCustomCreationFunction<T>(func)`, `DeleteAndDispose()`,
static `GetSavePath(name)`. There is a non-MonoBehaviour generic form too:
`LocalNeuroContinuousSave<T>.CreateInPersistedData(fileName, createFunc)`.

Lower level: `LocalNeuroStorage` - `Save<T>(obj, name)`, `TryLoad<T>(name)`, `Delete(name)`,
`GetPath(name)`, over binary files in `Application.persistentDataPath`.

## Assets

Unity objects cannot be embedded in neuro data. Reference them by address instead - the asset must be
Addressable or in a `Resources` folder **to load at runtime**.

The address itself is not an Addressables key: `AssetAddressEditorUtils.GetAddress` writes the
`Resources` path for an asset under `Resources`, and otherwise the plain asset **GUID**
(`<guid>[SubName]` for a sub-asset). So in the editor an address resolves through the AssetDatabase
whether or not the asset is Addressable - `AssetAddressEditorUtils.LoadObjectFromAddress(address)`
is the synchronous editor-only load, which is what an editor tool that has to resolve an asset
during a repaint wants. `NeuroAssetAddressValidator` only checks `Resources.Load` or
`AssetDatabase.GUIDToAssetPath`, so content tests pass on a non-Addressable asset too, and the
missing Addressables entry surfaces only as a failed load in a build.

**Whenever you point an `AssetAddress` at an asset, make that asset Addressable in the same change**
(unless it lives under `Resources`). The inspector's picker offers to do this for you, but anything
that writes an address without it does not: an editor script, an `eval`, or hand-edited neuro JSON.
Nothing else will catch it - the editor loads it, content validation passes, and the build fails.
From an editor script call `AssetAddressEditorUtils.MakeAddressable(obj)`. It adds the asset to the
default group, does nothing if the asset is already Addressable, and pops a dialog (so it isn't a
silent no-op) if Addressables isn't set up or the asset is under `Resources`. To check first, use
`AssetAddressEditorUtils.IsAddressablePath(path)`. The Addressables key it sets is only a label.
Loads go by GUID, so changing the key does not break anything. That needs the group to keep
*Include GUIDs in Catalog* on, which is the default.

To sweep the whole database after the fact, use **Tools/Neuro/Make Asset Addresses Addressable**
(`AssetAddressablesFixer`). It visits every `AssetAddress` in every item, lists the assets that are
neither Addressable nor under `Resources`, and on confirm adds them to the default group, logging
which item and field used each one. Addresses that match no asset at all are logged as warnings.
`AssetAddressablesFixer.FindNonAddressable` is the same check without the change, for a script.

```csharp
[AssetType(typeof(Sprite))]                  // optional; filters the editor's picker
[Neuro(1)] public AssetAddress Icon;

var sprite = await obj.Icon.LoadAssetAsync<Sprite>();
obj.Icon.LoadAssetAsync<Sprite>(s => image.sprite = s);   // callback form
obj.Icon.LoadFromResources<Sprite>();                      // sync, Resources only
obj.Icon.LoadSceneAsync();
```

## Built-in Unity types

`NeuroDefaultUnityTypesHook` registers the common Unity structs so they need no attributes:
`Vector2/3/4`, `Vector2Int`, `Vector3Int`, `Quaternion`, `Matrix4x4`, `Color`, `Color32`,
`Gradient`, `AnimationCurve`, `Hash128`, `LayerMask`, `BoundingSphere`, `RangeInt`, `Plane`,
`Ray`, `Ray2D`, `RectOffset`. When `com.unity.mathematics` is in the project (built into the editor
from 6000.5, a registry package before that) it also covers `int2/3/4`, `uint2/3/4`, `float2/3/4`,
`bool2/3/4`, `quaternion` (json `x y z w`, like `Quaternion`) and `float4x4` (by column `c0..c3`). The
vectors draw as one row with their letters; the block is gated on the `NEURO_UNITY_MATHEMATICS` define
the runtime asmdef sets from that package. `double`/`half` vectors and other matrix sizes are not
registered - add them from your own hook if you author them.

Most write as an object (`"Pos": {"x": 1, "y": 2}`). **`Color` and `Color32` are hex strings** -
`"FFCC00"`, or `"FFCC0080"` when the alpha is not fully opaque - so hand-writing one as
`{"r": 0.5, ...}` fails the whole file's load. Reading also takes `RGB`/`RGBA`/`RRGGBB`/`RRGGBBAA`,
any case, optional `#`, plus the packed number they used to be. Those are told apart by json token
type (`NeuroJsonReader.CurrentValueIsString`), so `"281420"` is hex and `281420` is packed. Bad hex
reads as opaque black rather than throwing.

Binary stays packed: `Color` is `r | g<<12 | b<<24 | a<<36` scaled by 4095, `Color32` is
`r | g<<8 | b<<16 | a<<24`. **So json is 8 bits per channel where binary `Color` keeps 12.** `Color`
is LDR - channels clamp to 0..1, use a `Vector4` for HDR. `Gradient` stops use the `Color` codec.

Both directions are allocation free. Implemented in `NeuroDefaultUnityTypesHook.RegisterColorJson`
via `NeuroJsonSyncTypes.Register<T>`, which overrides only the json path.

Field initialisers work as defaults on these - `public Vector2Int Size = Vector2Int.one;` reads back
as `(1, 1)` from json that omits `Size`. The exception is a struct that does not implement
`IEquatable<>` of itself, which the defaulted `Sync` overload requires: `LayerMask`, `RangeInt`, `Ray`,
`Ray2D`, `BoundingSphere`, `Keyframe`, `GradientColorKey` and `GradientAlphaKey` read back as `default`
whatever the initialiser says, so an initialiser there is `Neuro025` - write the value into the data
instead. See [data-model.md](data-model.md#defaults) for what an
initialiser may be.

## Content validation

```csharp
public class TroopValidator : INeuroContentValidator<Troop>
{
    public void Test(Troop value, NeuroContentValidatorContext context)
    {
        if (value.Health < 1) context.AddProblem("Health must be at least 1");
    }
}
```

Found by assembly scan - no registration, and it works anywhere, though an `Editor` folder is the tidy
home. Runs live in the editor's `Tests` section (turns red on failure) and as an edit-mode test under
`NeuroContentTestsRunner > TestRefTables`, so validation failures break CI.

`NeuroContentValidatorContext` gives you `References`, `Stack` (where in the object graph you are),
`GetParentInStack(depth)`, `AddProblem` / `AddProblemWithoutPath`, and `SkipHeavyTests` for the live
in-editor pass. Built-in validators already check that every `AssetAddress` resolves and every
`Reference<>` points at something real.

## Editing data from your own editor scripts

```csharp
var item = NeuroDataProvider.GetSharedTable<Troop>("goblin");
item.Health = 120;
NeuroEditorDataProvider.Shared.SaveData(item);
```

`NeuroEditorDataProvider.Shared` also has `Add(newObj)`, `Delete(dataFile)`, `Find(type, id)`,
`FindNextId(type)`, `SetRefName(...)`, `ChangeRefId(...)` (returns everything it repointed) and
`Reload()`.

## Pointing the Neuro editor at an item

```csharp
var windows = Resources.FindObjectsOfTypeAll<NeuroEditorWindow>();
var editor = windows.Length > 0 ? windows[0].EditorElement : null;
editor?.SetSelectedItem(NeuroReferences.GetRootReferencable(item.GetType()), item.RefId);
```

Pass the root type - a subtype silently does nothing. `EditorElement` is null until the window has
drawn once. Each call adds a back-history entry, so compare `SelectedType` / `SelectedItemId` first
if it fires often. `GetWindow<NeuroEditorWindow>()` opens and focuses one - avoid it from Play mode.

To make the editor follow what the game shows, have runtime code raise a static event and subscribe
from an `[InitializeOnLoad]` class in an Editor folder; for scene objects, `Selection.selectionChanged`.

## Stripping data for builds

```csharp
public class TroopBuildProcessor : INeuroBundledDataResourcesForBuildProcessor
{
    public void PrepBeforeBuildProcessing(NeuroReferences refs, BuildReport report) { }

    public bool ProcessForInclusion(IReferencable referencable)
    {
        if (referencable is Troop t) t.DesignerNotes = null;
        return true;              // false excludes the item from the build entirely
    }
}
```

## Customising the editor UI

Cheap wins: `[DisplayName]` (on a **type** - renames it in dropdowns, and `"Core / Stats []"` nests it under
a "Core" header like a Unity menu path; it is ignored on a field. On a `[NeuroGlobalType]` it is the type's
entry in the Neuro Editor's type dropdown; on a subtype it is how the subtype picker and the "create" popup
list it, so `"Stage / Spawn creeps"` groups a big `IAction` family the same way. Read off the class itself,
never inherited - an unnamed subclass shows its class name),
`[Tooltip]` / `[Description]` (type or field), `[Header("> foldout")]` (a leading `>` turns the header into
a foldout holding every field down to the next `>` header - a plain `[Header]` after it lands inside, and a
bare `[Header(">")]` closes it),
`[Multiline]` / `[TextArea(minLines, maxLines)]` (string - `[TextArea]` also sizes the box),
`[Range(min, max)]` (draws `int`/`uint`/`long`/`float`/`double` as a slider with a number box, like
Unity's own inspector), `[Min]` (same numeric types - clamps on edit; ignored next to a `[Range]`),
`[Space]`, `[HideInInspector]` (field or property), `[InspectorStyle]` (`spaceBefore` / `spaceAfter`;
`horizontal: px` puts neighbouring fields on one row, `HideName = true` drops a field's name label - for a
horizontal row of a dropdown, an enum and a number that read fine on their own). Still **not** read - they
compile but do nothing here: `[Delayed]`, `[InspectorName]`, `[ColorUsage]`, `[GradientUsage]`,
`[NonReorderable]`, `[ContextMenuItem]`.

**Cloning a list element.** Every element of an editable list or array has a `❏` button at the top right of
its first row - beside the null tick on an object's foldout header - that inserts a deep copy directly
below it and selects it. Neuro types are copied through a bytes round trip (`CloneElement` in
`ObjectInspectorFields.Drawer.cs`), so the copy shares no lists or child objects with the original and
keeps its subtype; primitives, strings, enums, Unity objects and unregistered structs are copied as the
value. Dictionaries don't get one - a copy would collide on its key.

**`[ContextMenu]` methods** work as they do on a component: an instance method with no parameters marked
`[ContextMenu("Path")]` shows when its object is right-clicked - its foldout header, its fields' labels,
the space around them (a text box keeps its own cut / copy / paste). This works in any `ObjectInspector`,
not only the Neuro Editor. `/` in the path nests, `priority` orders, base classes' methods are included and
an override shows once. `[ContextMenu("Path", true)]` on a `bool` method with the same path greys the item
out when it returns false. The nearest object's items are at the top level and every enclosing object's go
under a submenu named after its type, so the root item's methods are reachable from inside a nested struct
too. When the method returns - or throws, since it may have half-changed the object - the change goes down
the normal edit path (saved to disk, one undo step) and the object is redrawn. A struct's method runs on a
copy that is then written back to its field. Items are greyed out where the controller's `CanEdit` says no.
Implemented in `ObjectInspector.ContextMenu.cs`; only an object whose type has such methods takes the
right-click, so an object without them never swallows a menu the host UI has of its own.

**Starting values for new objects.** `[NeuroCreateWith(nameof(Method))]` on a field names a static method
that makes the value the editor creates under it, in place of an empty `new T()` - so ticking a null
`ICondition` can hand back a half-filled `UserStatCondition` instead of opening the subtype picker on an
empty one. Runtime attribute, editor-only effect; nothing is serialised differently.

```csharp
[NeuroCreateWith(nameof(NewEnterCondition))]
[Neuro(9)] public ICondition EnterCondition;

static ICondition NewEnterCondition() => new UserStatCondition
{
    Stat = StatIds.CrownsStat,
    Comparison = ComparisonOperators.GreaterThanOrEquals,
};
```

- **Lookup**: a static method, public or not, on the field's declaring type or a base of it -
  `[NeuroCreateWith(typeof(Other), nameof(Other.Make))]` points elsewhere. One overload only.
- **Parameters**: none, or one - the field's owner (the object the field sits on; for a list element the
  object holding the list), passed when it is an instance of the parameter type, null otherwise.
- **The return type picks the slot.** Returning the field's type makes the field's value; on a list,
  array or dictionary field, returning the element (dictionary: value) type makes each element instead.
  Declare it exactly - a method returning `object` fits nothing.
- **When it runs**: ticking a null field's toggle (class, `T?`, list or dictionary), picking a subtype for
  a null value from the dropdown when the method makes that subtype, and adding to a list or array (the
  footer `+` and the empty list's `+`; new elements still null or default are filled). Not when switching
  an existing value's subtype - that keeps the old values - and not for root items in the Neuro Editor's
  `New` button.
- **Return a new object every call.** The editor stores whatever it gets, so a cached instance would be
  shared by every item created from it.
- A method that is missing or the wrong shape logs an error and the editor falls back to `new T()`; one
  that throws is logged the same way. `NeuroCreateWithTests` (edit-mode, ships with the editor assembly)
  fails on any `[NeuroCreateWith]` that does not resolve or whose return type fits neither slot.

Implemented in `NeuroCreateWith` (editor) plus the creation paths in `ObjectInspector` /
`ObjectInspectorFields`; `ObjectInspector.Data.Owner` carries the owner down.

## Searching the data

**⌕ Search**, next to the type dropdown in the Neuro Editor, finds a piece of text in field names (the code
side) or in values (the data side), across every file or only the item being edited. Type and the list
updates; each line is one field, `Rounds[2].Count = 12`, prefixed by the item it is in - `CreepTemplate > 2 :
hound` - unless the search is limited to this item. Clicking a line opens that item; Enter takes the first.
The two scope toggles and the this-item tick are remembered per user. It stops at 500 matches and says so.

Matching is a case-insensitive substring test on strings, nothing cleverer: a number matches what it prints,
an enum its name, a `Reference<>` its target's RefId (base36, as displayed) and RefName, a bool `true` /
`false`. The item's own RefName is searchable as the value of `RefName` even though it is not a `[Neuro]`
field. A field's name is tested once, on the field - not again on each element of a list it holds - and a
value only on a leaf, so a struct or list that matched by name shows `{n items}` / `{TypeName}` as its value.

The walk is `NeuroVisitor` with primitives on, which also hands over **enums** - both visitors do, since
0.2.1, whenever `visitPrimitiveValues` is true. `NeuroDataSearch` is the whole of it for a script:
`new NeuroDataSearch(references).Search(item, "damage", NeuroDataSearch.Scope.Both, results)`, and the
`IEnumerable<IReferencable>` overload for many items. `NeuroDataSearch.DescribeValue` is the text a value
matches on.

## Changing one field across a whole table

Right-click a number field in the Neuro Editor for **Multiply all…**, **Add to all…** and **Set all…** — the
same field, on every item of the table being edited. A popup asks for the number, says how many fields in
how many items it is about to touch, and previews what the one in front of you becomes. Applying saves every
item it changed and records **one** undo step for the whole sweep.

It works at any depth — `Attack > Damage` inside a nested struct, a field of a list element — because the
field is identified by a `NeuroFieldPath`, the chain of Neuro field names from the root, which is then
followed on the other items with `NeuroEditVisitor`. That walk hands out a writable `ref` all the way down,
so a number inside a struct inside a list lands back where it came from. **An index in the path is a
wildcard**: right-clicking `Rounds[2] > Count` changes the Count of *every* round of every item, not only the
third — which is the reading a bulk edit wants, and why the count is on screen before you apply.

Not offered where it would not mean anything: a read-only field, and anything inside a **dictionary** (the
walk reports a key and its value under the same name and index, so no path picks out one of them).

**A number is whatever is registered as one.** `int`/`uint`/`long`/`ulong`/`short`/`ushort`/`byte`/`sbyte`/
`float`/`double` are built in. Register your own next to its `NeuroSyncTypes.Register`, and a field of that
type gets the menu too, including one drawn by your own `ICustomNeuroEditorProvider`:

```csharp
NeuroBulkFieldEdit.Register<fp>(value => (double)value, number => (fp)number);
```

The pair is the same conversion the type's drawer already does. Arithmetic happens on the type itself, not
on whatever integer it is stored as, so a fixed-point value quantises exactly as saving the file would. An
integer takes the nearest whole number (×1.5 on a 5 gives 8, not 7) and stops at the ends of its range.

`NeuroBulkFieldEdit.Apply(provider, rootType, path, operation, operand, dryRun)` is the whole of it if you
want to drive it from a script; `dryRun: true` counts without writing.

Two hooks make this reachable from other inspectors: `IController.HasFieldContextMenu(Data)` and
`PopulateFieldContextMenu(Data, evt)` put items on a single field's right-click menu (the `[ContextMenu]`
mechanism above is per *object*). `NeuroObjectInspector` offers the bulk edit only when whoever drew it set
`BulkFieldEdit` to say which table the item came from, so a preview or debug view has no such menu.

**One-line structs.** `[InspectorStyle(Inline = true)]` on a struct or class draws it as a single row
instead of a foldout - wherever it appears: a list entry becomes `0  [stat ▾] [value]`, a field becomes
`Name  [stat ▾] [value]`. The first field takes the row's name, the rest are unlabelled; give a field
`[InspectorStyle(horizontal: 90)]` for a fixed width, otherwise it shares the remaining space. Add
`InlineFieldNames = true` when every field needs its own name - a vector's `x` `y` - and the row becomes
`Name  x [ ] y [ ]` with the row's name as its own leading label. `[Header]` inside the type is ignored,
and a null class value still shows the foldout so it can be created. For a struct you cannot attribute
(Unity's, a package's) call `NeuroSyncEditorFields.SetInline(typeof(float2), showFieldNames: true)` from
the same `INeuroCustomTypesRegistryHook` that registers its fields; the effect is identical, and the call
is stripped from player builds like `AddField`.

```csharp
[InspectorStyle(Inline = true)]
public struct StatValue
{
    [Neuro(1)] public Reference<Stat> Stat;
    [InspectorStyle(horizontal: 90)] [Neuro(2)] public long Value;
}
```

**Narrowing a reference dropdown.** Subclass `NeuroReferenceFilterAttribute` (runtime assembly, so the
attribute can sit on model fields) and decide per item in `Include(IReferencable, NeuroReferences)`; put
the attribute on the `Reference<T>` field or property. Both the Neuro Editor and the Unity inspector's
`Reference<T>` drawer list only the items it accepts, plus the current value, which is kept and marked
"(filtered out)" when it fails, so a stale selection can still be seen and changed. Several attributes on
one field must all accept an item. The dropdown never restricts the data; instead a stored value the
filter rejects is a content validation problem (`NeuroReferenceFilterValidator`, built in), so it shows
red in the editor's Tests section and fails `NeuroContentTestsRunner`. Pass `Validate = false` for a
filter that is only a convenience. The dropdown says when it is narrowed: a footer reads
"Showing 32 of 50, filtered by [ArmourOnly]", with an **Ignore [ArmourOnly]** button beside it that
drops the filter for that one popup (it is back on next time the dropdown is opened).

**It reaches down.** Put it on a list, struct or class field and every reference nested under that field
inherits it - each `Stat` inside a `List<StatValue>`, say - which is how a shared struct gets a different
filter per place it is used. The nearest member on the way out from the reference that carries any filter
attribute wins outright (no merging with outer ones); collection elements have no member of their own and
fall through to the collection's field. Override `AppliesTo(Type)` so a filter for one referencable type
is skipped by other reference types sharing the container - a `Reference<LocText>` next to the stat.
The Unity inspector drawer follows the same rule along the serialized property path, and so does the
validator, which reports the path (`Values[3].Property: #1e:damage is not allowed here by [ArmourOnly]`).

**Add a filter whenever you declare a `Reference<T>` field whose valid targets are a known subset** -
a category, a slot, a tag, a subtype - rather than leaving the dropdown open and relying on a comment.
Reuse an existing filter attribute if the project has one for that type; write a small subclass if not.
A filter you are unsure about is still worth adding with `Validate = false`.

```csharp
public class ArmourOnlyAttribute : NeuroReferenceFilterAttribute
{
    public override bool Include(IReferencable item, NeuroReferences refs)
        => item is Item i && i.Slot == ItemSlot.Armour;
    public override bool AppliesTo(Type refType) => typeof(Item).IsAssignableFrom(refType);
}

[ArmourOnly] [Neuro(1)] public Reference<Item> Chest;
[ArmourOnly(Validate = false)] [Neuro(2)] public Reference<Item> Preferred;   // dropdown only
[ArmourOnly] [Neuro(3)] public List<ItemStack> Wardrobe;   // every ItemStack.Item inside inherits it
```

**Filter buttons and sorts.** Two more attributes shape the same popup without restricting anything.
`NeuroReferenceFilterButtonsAttribute.GetButtons(refs)` yields `NeuroReferenceFilterButton`s (a name and
an `Include` predicate) - one attribute may yield many, so data-driven buttons (one per tag, per slot)
need one class. They show as a row of toggles under the search: **All** first, one active at a time,
each with its count. `NeuroReferenceSortAttribute` (`Name`, `Compare(a, b, refs)`, ties fall back to id)
adds a sort toggle after the built-in **Id** and **Name**, which sit beside the search field (narrowed to
60% of the popup to make room). Both choices are remembered per referencable
type in `SessionState` - shared by the Neuro Editor's item picker and every field listing that type,
gone on an editor restart - and they also order the item picker's ← / → buttons. The text search is
deliberately not remembered.

Put either attribute **on the referencable class** to offer it wherever that type is listed; it is found
by type and `AppliesTo` is never called. On a field (or an enclosing list/struct field, nearest member
wins, each kind resolved on its own) it adds buttons/sorts for that field after the class's own, and
`AppliesTo(Type)` skips other reference types sharing the container - same rules as the filter. Buttons
narrow inside any `NeuroReferenceFilterAttribute`; a button that would show nothing, or the same as All,
there is left out of that popup, and a remembered button that is missing or empty in a field falls back
to All for that list without being forgotten. The current value always stays listed, marked
"(not in <button>)". Buttons are never a validation rule. Toolkit's `StatTypeTagButtons` on `Stat` is the
data-driven shape.

**When to add them.** Give a referencable type filter buttons once its table holds more than a screenful
and its items fall into a few kinds the author thinks in - a subtype, a category tag, a slot, an enum.
Put them on the class, so the Neuro Editor's item picker gets them too; reach for the field form only
when one field wants a split nothing else does. Prefer one data-driven attribute (a button per subtype,
per tag) over hand-listing buttons, so a new kind shows up without a code change. Add a sort when authors
look for items by a number the data holds or derives - a price, an unlock level, a tier - rather than by
id or name. Keep both cheap: they run over the whole table each time the dropdown opens. Where a
`NeuroReferenceFilterAttribute` already cuts a field to one kind, it needs no buttons of its own; the
class's buttons drop out there by themselves.

```csharp
public class ItemSlotButtonsAttribute : NeuroReferenceFilterButtonsAttribute
{
    public override IEnumerable<NeuroReferenceFilterButton> GetButtons(NeuroReferences refs)
    {
        foreach (ItemSlot slot in Enum.GetValues(typeof(ItemSlot)))
            yield return new NeuroReferenceFilterButton(slot.ToString(), item => ((Item)item).Slot == slot);
    }
}
public class SortByPriceAttribute : NeuroReferenceSortAttribute
{
    public override string Name => "Price";
    public override int Compare(IReferencable a, IReferencable b, NeuroReferences refs)
        => ((Item)a).Price.CompareTo(((Item)b).Price);
}

[ItemSlotButtons] [SortByPrice]
[NeuroGlobalType(5)] public class Item : Referencable { ... }
```

**Narrowing a subtype picker.** `NeuroSubtypeFilterAttribute` is the same idea for a polymorphic field's
subtype dropdown and the "create" popup (a null field, a new list element): subclass it, decide per
`Include(Type subtype)`, and put it on the base class or interface - every field declared as that type picks
it up (read off the type and its base classes, not off interfaces a class implements). It is only a
convenience: the popup's footer reads "Showing 24 of 57, filtered by [HideInternalActions]" with a
**Show all** button that lists the rest for that one popup, the current value's type is always listed, a
filter that would leave nothing is ignored, and nothing is validated. Toolkit's `[HideInternalActions]` on
`IAction` is the shape.

Reference dropdown labels/icons: implement `INeuroRefDropDownCustomizable` /
`INeuroRefDropDownIconCustomizable`. Full custom drawers: `ICustomNeuroEditorProvider.CreateCustomDrawer`
returns a `VisualElement` for types you take over, `null` otherwise, with helpers on
`ObjectInspectorFields`. To add something **alongside** the normal drawing rather than replace it:

- `CreateCustomHeader(inspector, data, value)` goes at the top of an object's fields (only objects - a list
  is not one, and the root item is only reached this way).
- `DecorateField(inspector, data, element)` is handed every field once it is made - list elements and custom
  drawers included - and returns what to place: the element itself, or something wrapping it. Every provider
  gets a turn, in `Priority` order, each handed the last one's result (unlike the `Create*` calls, where the
  first non-null wins). Match on `data.MemberInfo` / `data.type`, read the holder off `data.Owner`, and hand
  anything else straight back; a list's elements carry the list's `MemberInfo`, so check `data.GetValue()`
  when you mean the list. `ObjectInspectorFields.WrapAbove` / `WrapBelow` / `WrapBeside` are the common
  wraps. The inspector's own look (background, tooltip) stays on the field and only its layout (`[Space]`,
  `Horizontal` width) moves to the wrapper, and the right-click menu stays on the field.
- `DecorateInlineField` is the same for a field that is one cell of a row - `data.Inline`: an inline type's
  fields, a dictionary entry's key and value, or a custom drawer's own row, which sets `Inline = true` on the
  `Data` it hands `ObjectInspectorFields.CreateField`. Whatever comes back sits in the row, so grow it
  sideways (`WrapBeside`). Kept apart so a block decorator matched by name never stacks things inside a row.

This API is documented as liable to change and is rarely what you want — prefer `INeuroContentValidator`
over drawing your own validation UI. If you are actually writing a drawer, read
[../EditorCustomisation.md](../EditorCustomisation.md), which has the full worked examples.
