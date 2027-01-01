using System.Collections;
using System.Collections.Specialized;
using System.Globalization;
using Axlis.ORM.Core;

// The page knows this class by its name only.
namespace Axlis.ORM.Core
{
    public class BaseItem
    {
        public virtual string? Id { get; set; }

        public virtual string? Name { get; set; }
    }

    public class ExtendedItem : BaseItem
    {
        public string Axes => "not a field";
    }
}

namespace Axlis.Migration.Snapshot.Tests
{
    public class ValueReaderTests
    {
        private static readonly Guid Id = new("aaaaaaaa-0000-0000-0000-000000000001");

        public enum Colour
        {
            Red,
        }

        public class Values
        {
            public string? Nothing => null;

            public Guid Guid => Id;

            public bool Flag => true;

            public int Number => 12;

            public double Fraction => 1.5;

            public Colour Colour => Colour.Red;

            public DateTime Date => new(2026, 12, 30, 12, 0, 0, DateTimeKind.Utc);

            public NameValueCollection Pairs => new() { { "b", "2" }, { "a", "1" } };

            public int[] Numbers => new[] { 2, 1 };

            public string this[int index] => "no property";

            public string WriteOnly
            {
                set => _ = value;
            }
        }

        public class Node
        {
            public virtual Guid Id { get; set; }

            public virtual Node? Next { get; set; }
        }

        public class Broken
        {
            public string Text => throw new InvalidOperationException("No value.");

            public IEnumerable Items => Fail();

            public string Other => "read";

            private static IEnumerable Fail()
            {
                yield return "one";
                throw new InvalidOperationException("No more.");
            }
        }

        public class Long
        {
            public IEnumerable<int> Numbers => Enumerable.Range(0, 51);
        }

        public class Before
        {
            public Guid Id { get; set; }

            public string Title => "Hello";

            public Before? Child { get; set; }
        }

        public class After : ExtendedItem
        {
            public string Title => "Hello";

            public After? Child { get; set; }
        }

        private static string Text(SortedDictionary<string, Snapshot.Node> properties)
        {
            var file = new SnapshotFile();
            var model = new SnapshotModel("Model", Id);
            model.Items.Add(new SnapshotItem(Id, "/item", properties));
            file.Models.Add(model);
            return SnapshotJson.Write(file);
        }

        [Fact]
        public void PlainValues_AreTextInOneCulture()
        {
            var culture = Thread.CurrentThread.CurrentCulture;
            Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
            try
            {
                var read = ValueReader.ReadModel(new Values(), Id);
                Assert.Equal(
                    new[] { "Colour", "Date", "Flag", "Fraction", "Guid", "Nothing", "Number", "Numbers", "Pairs" },
                    read.Keys);
                Assert.Equal("Red", read["Colour"].Text);
                Assert.Equal("2026-12-30T12:00:00 Utc", read["Date"].Text);
                Assert.Equal("1.5", read["Fraction"].Text);
                Assert.Equal("AAAAAAAA-0000-0000-0000-000000000001", read["Guid"].Text);
                Assert.Null(read["Nothing"].Text);
                Assert.Equal(new[] { "2", "1" }, read["Numbers"].Elements!.Select(element => element.Text));
                Assert.Equal(new[] { "a", "b" }, read["Pairs"].Properties!.Keys);
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = culture;
            }
        }

        [Fact]
        public void Models_AreReadTwoLevelsDeep()
        {
            var third = new Node { Id = Guid.NewGuid() };
            var second = new Node { Id = Guid.NewGuid(), Next = third };
            var first = new Node { Id = Guid.NewGuid(), Next = second };

            var read = ValueReader.ReadModel(new Node { Id = Id, Next = first }, Id);

            var deepest = read["Next"].Properties!["Next"];
            Assert.True(deepest.Properties!["Next"].IsCut);
        }

        [Fact]
        public void ItemThatIsOpen_IsCut()
        {
            var root = new Node { Id = Id };
            root.Next = new Node { Id = Guid.NewGuid(), Next = new Node { Id = Id } };

            var read = ValueReader.ReadModel(root, Id);

            Assert.True(read["Next"].Properties!["Next"].IsCut);
        }

        [Fact]
        public void List_StopsAfterFiftyElements()
        {
            var elements = ValueReader.ReadModel(new Long(), Id)["Numbers"].Elements!;

            Assert.Equal(51, elements.Count);
            Assert.True(elements[50].IsCut);
        }

        [Fact]
        public void GetterThatThrows_GivesAnError()
        {
            var read = ValueReader.ReadModel(new Broken(), Id);

            Assert.Equal("InvalidOperationException: No value.", read["Text"].Error);
            Assert.Equal("InvalidOperationException: No more.", read["Items"].Error);
            Assert.Equal("read", read["Other"].Text);
        }

        [Fact]
        public void ConvertedClass_IsReadLikeTheClassItCameFrom()
        {
            var childId = Guid.NewGuid();
            var before = ValueReader.ReadModel(
                new Before { Id = Id, Child = new Before { Id = childId, Child = new Before { Id = Id } } }, Id);
            var converted = new After
            {
                Id = Format(Id),
                Name = "item",
                Child = new After { Id = Format(childId), Child = new After { Id = Format(Id) } },
            };

            var after = ValueReader.ReadModel(converted, Id, before);

            Assert.Equal(Text(before), Text(after));
        }

        [Fact]
        public void ConvertedClass_WithoutAnEarlierSnapshot_LeavesOutTheMembersOfExtendedItem()
        {
            var read = ValueReader.ReadModel(new After { Id = Format(Id), Name = "item" }, Id);

            Assert.Equal(new[] { "Child", "Title" }, read.Keys);
        }

        private static string Format(Guid id) => id.ToString("D").ToUpperInvariant();
    }
}
