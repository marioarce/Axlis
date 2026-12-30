using Axlis.ORM.GraphQL.Queries;

namespace Axlis.ORM.GraphQL.Tests;

/// <summary>Tests for the number of entities that a request can return.</summary>
public sealed class ChildPageSizesTests
{
    /// <summary>Every batch size leaves room for the targets of reference fields.</summary>
    [Fact]
    public void ForItems_AnyNumberOfItems_StaysBelowTheLimit()
    {
        for (var items = 1; items <= ChildPageSizes.MaxItemsPerRequest; items++)
        {
            var sizes = ChildPageSizes.ForItems(items);

            Assert.InRange(items * sizes.TreeEntities, 1, ChildPageSizes.MaxEntitiesPerRequest * 65 / 100);
            Assert.InRange(sizes.Children, 1, 50);
        }
    }

    /// <summary>Only the item and its children have children in the response. Each further level multiplies them.</summary>
    [Fact]
    public void GetItemByPathQuery_AsksForChildrenTwice()
        => Assert.Equal(3, GetItemByPathQuery.Query.Split("children (first:").Length);
}
