namespace Axlis.ORM.GraphQL.Queries;

/// <summary>Fragments shared by the queries that load an item with its children. All of them use the variable <c>$idFormat</c>.</summary>
internal static class ItemFragments
{
    /// <summary>
    /// A child with the first page of its own children. Uses the variable <c>$nestedChildrenFirst</c>.
    /// Has no parent, because the parent is the item that was asked for.
    /// </summary>
    public const string Child = @"fragment ItemChild on Item {
  ...ItemDetails
  children (first: $nestedChildrenFirst) {
    total
    pageInfo {
      hasNext
      endCursor
    }
    results {
      ...ItemDetailsDepth2
    }
  }
}

";

    /// <summary>All fields of an item, with the items that its reference fields point to.</summary>
    public const string Details = @"fragment ItemDetails on Item {
  __typename
  id(format: $idFormat)
  name
  displayName
  path
  version
  hasChildren
  template {
    id(format: $idFormat)
    name
  }
  fields {
    ... on TextField {
      __typename
      id(format: $idFormat)
      name
      value
      jsonValue
    }
    ... on RichTextField {
      __typename
      id(format: $idFormat)
      name
      value
      jsonValue
    }
    ... on CheckboxField {
      __typename
      id(format: $idFormat)
      name
      value
      boolValue
      jsonValue
    }
    ... on NumberField {
      __typename
      id(format: $idFormat)
      name
      value
      numberValue
      jsonValue
    }
    ... on DateField {
      __typename
      id(format: $idFormat)
      name
      value
      dateValue
      jsonValue
    }
    ... on ImageField {
      __typename
      id(format: $idFormat)
      name
      description
      extension
      keywords
      value
      jsonValue
      height
      width
      size
      src
      title
    }
    ... on LinkField {
      __typename
      id(format: $idFormat)
      name
      value
      #jsonValue
      linkType
      text
      target
      targetItem {
        ...ItemDetailsDepth2
      }
    }
    ... on MultilistField {
      __typename
      id(format: $idFormat)
      name
      count
      value
      #jsonValue
      targetIds
      targetItems {
        ...ItemDetailsDepth2
      }
    }
    ... on LookupField {
      __typename
      id(format: $idFormat)
      name
      targetId(format: $idFormat)
      targetItem {
        ...ItemDetailsDepth2
      }
      value
      #jsonValue
    }
  }
}

";

    /// <summary>All fields of an item, without the items that its reference fields point to.</summary>
    public const string DetailsDepth2 = @"fragment ItemDetailsDepth2 on Item {
  __typename
  id(format: $idFormat)
  name
  displayName
  path
  version
  hasChildren
  template {
    id(format: $idFormat)
    name
  }
  fields {
    ... on TextField {
      __typename
      id(format: $idFormat)
      name
      value
      jsonValue
    }
    ... on RichTextField {
      __typename
      id(format: $idFormat)
      name
      value
      jsonValue
    }
    ... on CheckboxField {
      __typename
      id(format: $idFormat)
      name
      value
      boolValue
      jsonValue
    }
    ... on NumberField {
      __typename
      id(format: $idFormat)
      name
      value
      numberValue
      jsonValue
    }
    ... on DateField {
      __typename
      id(format: $idFormat)
      name
      value
      dateValue
      jsonValue
    }
    ... on ImageField {
      __typename
      id(format: $idFormat)
      name
      description
      extension
      keywords
      value
      jsonValue
      height
      width
      size
      src
      title
    }
    ... on LinkField {
      __typename
      id(format: $idFormat)
      name
      value
      #jsonValue
      linkType
      text
      target
    }
    ... on MultilistField {
      __typename
      id(format: $idFormat)
      name
      count
      value
      #jsonValue
      targetIds
    }
    ... on LookupField {
      __typename
      id(format: $idFormat)
      name
      targetId(format: $idFormat)
      value
      #jsonValue
    }
  }
}
";
}
