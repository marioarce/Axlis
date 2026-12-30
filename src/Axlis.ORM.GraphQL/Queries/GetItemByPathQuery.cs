namespace Axlis.ORM.GraphQL.Queries;

/// <summary>
/// Contains the GraphQL query for retrieving a Sitecore item by path or ID with its surroundings:
/// two levels of parents, the first page of children, and the first page of their children.
/// </summary>
public static class GetItemByPathQuery
{
    /// <summary>
    /// GraphQL query to retrieve an item by path or ID, with its parents, the first page of children,
    /// and field target items. The page sizes are optional variables. See <see cref="ChildPageSizes"/>.
    /// </summary>
    public const string Query = @"
query GetItemByPath($path: String!, $childrenFirst: Int = 50, $nestedChildrenFirst: Int = 10) {
  item(path: $path, language: ""en"") {
    ...ItemData
  }
}

fragment ItemData on Item {
  ...ItemDetails
  parent {
    ...ItemDetails
    parent {
      ...ItemDetailsDepth2
    }
  }
  children (first: $childrenFirst) {
    total
    pageInfo {
      hasNext
      endCursor
    }
    results {
      ...ItemChild
    }
  }
}

" + ItemFragments.Child + ItemFragments.Details + ItemFragments.DetailsDepth2;
}
