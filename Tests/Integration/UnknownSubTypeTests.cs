using System.Collections.Generic;
using Ninjadini.Neuro.Sync;
using NUnit.Framework;

namespace Ninjadini.Neuro.IntegrationTests
{
    // Two trees that agree on the wire: the "Old" one is what an earlier build wrote, the "New" one is the
    // build reading it, which has dropped sub types 2 and 3.

    [Neuro(0)]
    public partial interface IUnknownSubOld
    {
    }

    [Neuro(1)]
    public partial class UnknownSubOldKept : IUnknownSubOld
    {
        [Neuro(1)] public int Value;
    }

    [Neuro(2)]
    public partial class UnknownSubOldDropped : IUnknownSubOld
    {
        [Neuro(1)] public int Value;
        [Neuro(2)] public List<int> Numbers;
        [Neuro(3)] public UnknownSubOldInner Inner;
        [Neuro(4)] public string Text;
    }

    /// A class rooted tree: a dropped sub class's base class fields are written in their own block after
    /// its own, which the skip has to step over too.
    public partial class UnknownSubOldBase
    {
        [Neuro(1)] public int BaseValue;
    }

    [Neuro(1)]
    public partial class UnknownSubOldBaseDropped : UnknownSubOldBase
    {
        [Neuro(1)] public int SubValue;
    }

    public partial class UnknownSubOldInner
    {
        [Neuro(1)] public int Value;
    }

    public partial class UnknownSubOldHolder
    {
        [Neuro(1)] public List<IUnknownSubOld> Items;
        [Neuro(2)] public Dictionary<int, IUnknownSubOld> Map;
        [Neuro(3)] public int After;
        [Neuro(4)] public List<UnknownSubOldBase> Bases;
        [Neuro(5)] public IUnknownSubOld Single;
        [Neuro(6)] public List<UnknownSubOldLet> Lets;
        [Neuro(7)] public int Last;
    }

    /// The shape of Toolkit's RewardLet: a struct in a list whose polymorphic object is a field.
    public partial struct UnknownSubOldLet
    {
        [Neuro(1)] public int Uid;
        [Neuro(2)] public IUnknownSubOld Item;
        [Neuro(3)] public int Tail;
    }

    [Neuro(0)]
    public partial interface IUnknownSubNew
    {
    }

    [Neuro(1)]
    public partial class UnknownSubNewKept : IUnknownSubNew
    {
        [Neuro(1)] public int Value;
    }

    /// No sub classes left at all.
    public partial class UnknownSubNewBase
    {
        [Neuro(1)] public int BaseValue;
    }

    public partial class UnknownSubNewHolder
    {
        [Neuro(1)] public List<IUnknownSubNew> Items;
        [Neuro(2)] public Dictionary<int, IUnknownSubNew> Map;
        [Neuro(3)] public int After;
        [Neuro(4)] public List<UnknownSubNewBase> Bases;
        [Neuro(5)] public IUnknownSubNew Single;
        [Neuro(6)] public List<UnknownSubNewLet> Lets;
        [Neuro(7)] public int Last;
    }

    public partial struct UnknownSubNewLet
    {
        [Neuro(1)] public int Uid;
        [Neuro(2)] public IUnknownSubNew Item;
        [Neuro(3)] public int Tail;
    }

    /// A list or dictionary item whose sub type tag this build doesn't know is skipped, and a field holding
    /// one reads as null - nothing throws, and everything around it still reads. A save holding one object
    /// of a retired class used to fail to load as a whole.
    public class UnknownSubTypeTests
    {
        [SetUp]
        public void SetUp()
        {
            NeuroSyncTypes.TryRegisterAllAssemblies();
        }

        static UnknownSubOldDropped Dropped(int value) => new UnknownSubOldDropped
        {
            Value = value,
            Numbers = new List<int> { 1, 2, 3 },
            Inner = new UnknownSubOldInner { Value = 99 },
            Text = "gone"
        };

        static byte[] WriteOld()
        {
            var old = new UnknownSubOldHolder
            {
                Items = new List<IUnknownSubOld>
                {
                    Dropped(10),
                    new UnknownSubOldKept { Value = 1 },
                    null,
                    new UnknownSubOldKept { Value = 2 },
                    Dropped(30),
                },
                Map = new Dictionary<int, IUnknownSubOld>
                {
                    { 1, new UnknownSubOldKept { Value = 5 } },
                    { 2, Dropped(40) },
                    { 4, new UnknownSubOldKept { Value = 6 } },
                },
                After = 77,
                Bases = new List<UnknownSubOldBase>
                {
                    new UnknownSubOldBase { BaseValue = 1 },
                    new UnknownSubOldBaseDropped { BaseValue = 2, SubValue = 3 },
                    new UnknownSubOldBase { BaseValue = 4 },
                },
                Single = Dropped(60),
                Lets = new List<UnknownSubOldLet>
                {
                    new UnknownSubOldLet { Uid = 1, Item = new UnknownSubOldKept { Value = 7 }, Tail = 11 },
                    new UnknownSubOldLet { Uid = 2, Item = Dropped(70), Tail = 12 },
                    new UnknownSubOldLet { Uid = 3, Item = new UnknownSubOldKept { Value = 8 }, Tail = 13 },
                },
                Last = 88
            };
            return NeuroBytesWriter.Shared.Write(old).ToArray();
        }

        [Test]
        public void Binary_SkipsUnknownSubTypes()
        {
            var back = NeuroBytesReader.Shared.Read<UnknownSubNewHolder>(WriteOld());

            Assert.That(back.Items, Has.Count.EqualTo(3));
            Assert.That(((UnknownSubNewKept)back.Items[0]).Value, Is.EqualTo(1));
            Assert.That(back.Items[1], Is.Null);
            Assert.That(((UnknownSubNewKept)back.Items[2]).Value, Is.EqualTo(2));

            Assert.That(back.Map.Keys, Is.EquivalentTo(new[] { 1, 4 }));
            Assert.That(((UnknownSubNewKept)back.Map[1]).Value, Is.EqualTo(5));
            Assert.That(((UnknownSubNewKept)back.Map[4]).Value, Is.EqualTo(6));

            Assert.That(back.After, Is.EqualTo(77));

            Assert.That(back.Bases, Has.Count.EqualTo(2));
            Assert.That(back.Bases[0].BaseValue, Is.EqualTo(1));
            Assert.That(back.Bases[1].BaseValue, Is.EqualTo(4));
        }

        [Test]
        public void Binary_UnknownSubTypeFieldReadsAsNull()
        {
            var back = NeuroBytesReader.Shared.Read<UnknownSubNewHolder>(WriteOld());

            Assert.That(back.Single, Is.Null);

            Assert.That(back.Lets, Has.Count.EqualTo(3));
            Assert.That(back.Lets[0].Uid, Is.EqualTo(1));
            Assert.That(((UnknownSubNewKept)back.Lets[0].Item).Value, Is.EqualTo(7));
            Assert.That(back.Lets[0].Tail, Is.EqualTo(11));
            Assert.That(back.Lets[1].Uid, Is.EqualTo(2));
            Assert.That(back.Lets[1].Item, Is.Null);
            Assert.That(back.Lets[1].Tail, Is.EqualTo(12));
            Assert.That(((UnknownSubNewKept)back.Lets[2].Item).Value, Is.EqualTo(8));
            Assert.That(back.Lets[2].Tail, Is.EqualTo(13));

            Assert.That(back.Last, Is.EqualTo(88));
        }

        /// A field that already held an object is cleared, not left holding the old one.
        [Test]
        public void Binary_UnknownSubTypeFieldClearsExisting()
        {
            var existing = new UnknownSubNewHolder { Single = new UnknownSubNewKept { Value = -1 } };
            NeuroBytesReader.Shared.Read(WriteOld(), ref existing);
            Assert.That(existing.Single, Is.Null);
            Assert.That(existing.Last, Is.EqualTo(88));
        }

        /// Reading into a list that already holds more items than survive must not leave stale ones behind.
        [Test]
        public void Binary_SkipsUnknownSubTypes_IntoExistingList()
        {
            var existing = new UnknownSubNewHolder
            {
                Items = new List<IUnknownSubNew>
                {
                    new UnknownSubNewKept { Value = -1 },
                    new UnknownSubNewKept { Value = -2 },
                    new UnknownSubNewKept { Value = -3 },
                    new UnknownSubNewKept { Value = -4 },
                    new UnknownSubNewKept { Value = -5 },
                    new UnknownSubNewKept { Value = -6 },
                }
            };
            NeuroBytesReader.Shared.Read(WriteOld(), ref existing);

            Assert.That(existing.Items, Has.Count.EqualTo(3));
            Assert.That(((UnknownSubNewKept)existing.Items[0]).Value, Is.EqualTo(1));
            Assert.That(existing.Items[1], Is.Null);
            Assert.That(((UnknownSubNewKept)existing.Items[2]).Value, Is.EqualTo(2));
        }

        /// The same bytes still read in full by the build that knows every class.
        [Test]
        public void Binary_KnownSubTypesStillRead()
        {
            var back = NeuroBytesReader.Shared.Read<UnknownSubOldHolder>(WriteOld());
            Assert.That(back.Items, Has.Count.EqualTo(5));
            var dropped = (UnknownSubOldDropped)back.Items[0];
            Assert.That(dropped.Numbers, Is.EqualTo(new[] { 1, 2, 3 }));
            Assert.That(dropped.Inner.Value, Is.EqualTo(99));
            Assert.That(back.Map, Has.Count.EqualTo(3));
            Assert.That(back.After, Is.EqualTo(77));
            Assert.That(((UnknownSubOldDropped)back.Single).Value, Is.EqualTo(60));
            Assert.That(((UnknownSubOldDropped)back.Lets[1].Item).Inner.Value, Is.EqualTo(99));
            Assert.That(back.Last, Is.EqualTo(88));
            var sub = (UnknownSubOldBaseDropped)back.Bases[1];
            Assert.That(sub.BaseValue, Is.EqualTo(2));
            Assert.That(sub.SubValue, Is.EqualTo(3));
        }
    }
}
