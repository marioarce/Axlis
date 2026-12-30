namespace Axlis.ORM.GraphQL.Queries;

/// <summary>Contains the GraphQL query for retrieving one page of the children of an item.</summary>
internal static class GetItemChildrenQuery
{
    /// <summary>
    /// GraphQL query to retrieve the children that follow the cursor <c>$after</c>, with the same data
    /// that <see cref="GetItemByPathQuery"/> returns for the first page.
    /// </summary>
    public const string Query = @"
query GetItemChildren($path: String!, $language: String!, $idFormat: String, $after: String, $childrenFirst: Int, $nestedChildrenFirst: Int) {
  item(path: $path, language: $language) {
    children (first: $childrenFirst, after: $after) {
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
}

" + ItemFragments.Child + ItemFragments.Details + ItemFragments.DetailsDepth2;
}
