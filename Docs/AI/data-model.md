# Neuro data model

## Attributes

| Attribute | Target | Meaning |
|---|---|---|
| `[Neuro(uint tag)]` | field | Serialised field. Tag unique within the declaring class. |
| `[Neuro(uint tag)]` | class / struct / interface | Marks a polymorphic subtype (tag unique among all subtypes of the same root). On a root type the tag is never written, so bare `[Neuro]` opts it in (needed under `NEURO_FAST_CODEGEN`, or on a root with no fields). |
| `[NeuroGlobalType(uint id)]` | class / interface | Globally unique type id. **Required** on every root `IReferencable`. Also what makes `WriteGlobalTyped`/`ReadGlobalTyped` possible. |
| `[ReservedNeuroTag(uint tag)]` | class | Tombstones a retired tag so it can never be reused. Repeatable. |
| `[assembly: Neuro]` | assembly | Opts the assembly in under `NEURO_FAST_CODEGEN`. |
| `[LinkedReference(Type to, string toName, string fromName, bool optional)]` | class | Declares that this referencable is paired with an item of another type sharing the same RefId. Resolve with `references.GetLinkedRef<T>(item)`. |

Unity-editor-only presentation attributes: `[DisplayName]`, `[Tooltip]` / `[Description]`, `[Header]`
(prefix the text with `"> "` for a foldout), `[InspectorStyle(spaceBefore, spaceAfter, horizontal)]`,
`[AssetType(typeof(Sprite))]`.

## Supported field types

**Primitives:** `bool`, `int`, `uint`, `long`, `ulong`, `float`, `double`, `string`, any `enum`.

**Built-in structs:** `DateTime` (ms precision, Kind preserved), `DateTimeOffset` (ms + offset),
`TimeSpan` (ms), `Guid`, `Uri` (round-trips `OriginalString`), `Version` (unset Build/Revision stay unset).

**Composites:** nested neuro classes and structs, `List<T>`, `Dictionary<K,V>`, `T?` for any struct,
`Reference<T>`, `AssetAddress` (Unity).

**Unity types** (registered automatically by `NeuroDefaultUnityTypesHook`): `Vector2/3/4`,
`Vector2Int`, `Vector3Int`, `Quaternion`, `Matrix4x4`, `Color`, `Color32`, `Gradient`,
`GradientColorKey`, `GradientAlphaKey`, `AnimationCurve`, `Keyframe`, `Rect`, `RectInt`, `RectOffset`,
`Bounds`, `BoundsInt`, `BoundingSphere`, `Plane`, `Ray`, `Ray2D`, `RangeInt`, `LayerMask`, `Hash128`.

**Rejected**, with a compile error rather than a runtime surprise: arrays, `HashSet`, `IReadOnlyList`,
any other generic; `byte`, `sbyte`, `short`, `ushort`, `char`, `decimal`; generic type arguments that are
themselves generic (except `Reference<>`); `[NeuroGlobalType]` on an interface (`Neuro314` - put it on a
base class, or register it by hand from a registry hook); `Reference<>` to anything but the root
referencable type (`Neuro315`).

A **dictionary key** must be a single value - a string, an enum, a number, `DateTime`/`TimeSpan` or a
`Reference<>`. A key made of `[Neuro]` fields is rejected (`Neuro101`): json spells keys out as object
names, and the binary format writes a key with no terminator after it, so there is nowhere for a second
field to go. Move the object into the value and key the dictionary by one of its fields instead.

For `byte`/`short` use `int` - values are varint encoded, so a narrow type saves nothing. For `char` use
`string`. For `decimal` use `double`, or a `long` of scaled units.

## Defaults

A field initialiser is the serialization default: writers skip a field still holding it, and readers
write it back when the data does not carry the field. Codegen rebuilds the initialiser into the
generated `Sync` call, so it has to be something it can rebuild:

- a literal - `5`, `-5`, `1.5f`, `true`, `default`
- a const, a static field or a static property - `Vector2Int.one`, `float.NaN`, an enum member
- a static method call - `FPUtils.FromInt(10)`, `TimeSpan.FromSeconds(0.25)`
- `new T(...)`, with or without the type name, where every argument is one of the above
- an expression the compiler folds to a constant - `1 + 2`

Anything else is `Neuro024` rather than a guess: an instance member, a private one the generated file
can not reach, an object initialiser (`new Vec { x = 1 }`). Rewrite it as one of the forms above, or as
a static readonly field holding the value.

A default that **runs** something - a property getter, a method, a constructor - is held in a
`internal static readonly` field on the generated registry class and named from the `Sync` call, so it
is built once at class init rather than on every read and write of every object. Ones that just name a
value stay inline. Nothing to do either way; it only matters when reading generated source.

Two kinds of field never carry a default at all:

- **Class typed fields** (including `string` and `List<>`) read back as null when the data omits them.
  An initialiser there is not an error - `= new List<int>()` is worth writing for other reasons - it
  just is not a default. To have the editor start a newly created one half filled in, see
  `[NeuroCreateWith]` in [unity.md](unity.md#customising-the-editor-ui).
- **Structs that do not implement `IEquatable<>` of themselves**, which the defaulted `Sync` overload
  requires - among the Unity types that is `LayerMask`, `RangeInt`, `Ray`, `Ray2D`, `BoundingSphere`,
  `Keyframe`, `GradientColorKey` and `GradientAlphaKey`. `T?` is one of these too, and always reads back
  as null. An initialiser on one of these is `Neuro025`: write the value into the data instead.

## Referencable items

```csharp
public interface IReferencable { uint RefId { get; set; } string RefName { get; set; } }
public abstract class Referencable : IReferencable { }        // the usual base class
public interface ISingletonReferencable : IReferencable { }   // exactly one item; RefId is fixed at 1
```

`RefId` is a `uint`, unique per root type, and is what links are stored as. `RefName` is a
human-readable label and need not be unique. Newly created ids are random by default, so two branches do
not collide on merge, or the lowest free one if the project or type asks for it, and never one an item
once had - see "How a new item's id is picked" in [unity.md](unity.md).

`Reference<T>` is a struct wrapping just the `RefId`. It implicitly converts to/from `uint` and from `T`,
and compares by id. `HasRefId` / `HasNoRefId` test for unset. Resolve with `GetValue()`,
`GetValue(NeuroReferences)` or `GetValue(NeuroReferenceTable<T>)`.

`T` must be the **root** referencable type - the class directly under `Referencable`, the one the ids are
unique per. A subclass there is a compile error (`Neuro315`), because every subclass is registered in the
root's table: the stored id could be any subclass of the root, so `Reference<Sub>` would be a static type
the data never promised. Declare the root and cast the resolved value where the subclass is needed.

### Subclassing a referencable root

Subclasses of a root referencable are allowed and land in the root's table: `[NeuroGlobalType(26)] class
Perk : Referencable` with `[Neuro(1)] class PassivePerk : Perk`, `[Neuro(2)] class ModPerk : Perk`. A
`Reference<Perk>` resolves to whichever subclass the item is, and the json file carries `"-subType":
"2:ModPerk"` at the top level. Two things the generator needs for this to work:

- **Put a bare `[Neuro]` on the root next to `[NeuroGlobalType]`.** Under `NEURO_FAST_CODEGEN` the
  generator only recognises a base class by its class-level `[Neuro]`; with the global type id alone it
  emits no `RegisterSubClass` for the subclasses, every file reads back as the root type, and asking for
  a subclass tag throws `Base type X, requested by Y is not registered`.
- **Do not make the root `abstract`.** The generated sync constructs the root itself and NREs on read
  (`NeuroTypesRegister.cs` inside `RegisterTypes`). Keep it concrete and refuse a bare root in a content
  validator instead.

## Polymorphism

```csharp
public class BaseEntity                     // root: has fields, so no class attribute needed
{
    [Neuro(1)] public string Name;
}

[Neuro(1)] public class Vehicle : BaseEntity { [Neuro(1)] public float Speed; }
[Neuro(2)] public class Character : BaseEntity { }
[Neuro(3)] public class Player : Character { }   // still needs its own tag, unique across the whole tree
```

A root with **no** neuro fields must declare itself with `[Neuro]` (class, struct or interface - a root's
tag is never written, so a number there is noise). Only subtypes need a non-zero tag; `[Neuro]` on a
subtype is a `Neuro002` error.

Field tags restart at 1 in each class in the chain - they are scoped to the declaring class. Subtype
tags are scoped to the whole inheritance tree. Multiple inheritance paths (two neuro roots) are not
supported.

## Backwards compatibility

Follow protobuf's rules.

- **Safe:** adding fields; removing fields; removing classes; renaming fields and classes - though a
  rename loses the data in JSON, which is keyed by name (binary is keyed by tag).
- **Breaking:** reusing a retired tag; changing a field's type without changing its tag; reusing a
  retired subtype tag; restructuring a polymorphic hierarchy.
- Reading data with unknown tags in it is fine - they are skipped.
- **Binary data holding an object of an unknown sub class still reads**: a list or dictionary leaves
  the item out, and a field holding one reads as null - everything around it reads as usual. So
  removing a class costs the objects of it, not the whole read (a save's list of modules, a queued
  reward). Code reading such data must expect the nulls. A top-level object of an unknown class, and
  JSON, still throw ("Sub type tag ... is not registered").

## Picking the next free tag

Do not scan the codebase for used tags - the compiler already knows them and will tell you.

**Write `0` and read the error.** Zero is never valid on a field or a global type id, and on a class only
an interface root may keep it, so writing it is already a compile error - and the error answers the
question. (The `[assembly: Neuro]` opt-in is not a tag and is unaffected.)

```csharp
[Neuro(0)] public string myNewField;
// Neuro301: Neuro field attribute tag of `Troop.myNewField` must be between 1 and 2147483647.
//           Used tags: 1-2, 4. Next free: 3. Full list: 1=DisplayName; 2=Health; 4=Weapons
```

Scope of the answer differs by attribute, because the scopes differ:

| Written | Error | Scope of "next free" |
|---|---|---|
| `[Neuro(0)]` on a field | `Neuro301` | that class's fields |
| `[Neuro(0)]` on a subclass | `Neuro305` | the whole inheritance tree |
| `[NeuroGlobalType(0)]` | `Neuro313` | the assembly being compiled |

Conflict errors (`Neuro300`, `Neuro303`, `Neuro304`, `Neuro310`) carry the same
`Used tags: ... Next free: ... Full list: ...` summary, and `[ReservedNeuroTag]` entries count as taken.

**Without provoking an error:** every generated `NeuroTypesRegister` file opens with a tag map listing
each root's subtype tags and every global type id, with the next free number for each. Field tags are
not in it - they are per class, so they are already together in the file being edited.

`Neuro305`/`Neuro313` and the tag map come from the code generation step, which **Unity does not show
diagnostics for** - in Unity those two surface as `Neuro002`/`Neuro311` ("must be between 1 and ...")
and the tag map has to be read from the generated file. `Neuro300`/`Neuro301` come from the analyzer and
show everywhere.

All of it is limited to the assembly being compiled. A global type id that looks free may be taken in
another asmdef; `Tools > Neuro > Type Mapping Debugger` in Unity is the only view across all of them.

## Codegen errors

Violations of the rules above are compile errors prefixed `Neuro` (`Neuro022`, `Neuro024`, `Neuro025`, `Neuro101`, `Neuro102`,
`Neuro300`, `Neuro303`, `Neuro312`, `Neuro404`, `Neuro405`, `Neuro406`, ...). The messages state the
cause and the fix, so read the error text rather than guessing from the code alone. Every descriptor is
declared in one place if you need the full list: `Development~/Ninjadini.Neuro.CodeGen/NeuroSourceAnalyzer.cs`.
