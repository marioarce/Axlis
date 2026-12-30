namespace Axlis.ORM.GraphQL.Queries;

/// <summary>
/// Contains the GraphQL query for retrieving a Sitecore item by path or ID with its surroundings:
/// two levels of parents, the first page of children, and the first page of their children.
/// </summary>
public static class GetItemByPathQuery
{
    /// <summary>
    /// GraphQL query to retrieve an item by path or ID, with its parents, the first page of children,
    /// and field target items. All arguments are variables, because Experience Edge does not allow a mix
    /// of variables and literals. <see cref="ChildPageSizes"/> has the page sizes.
    /// </summary>
    public const string Query = @"
query GetItemByPath($path: String!, $language: String!, $idFormat: String, $childrenFirst: Int, $nestedChildrenFirst: Int) {
  item(path: $path, language: $language) {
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
