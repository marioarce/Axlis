namespace Axlis.ORM.GraphQL.Queries;

/// <summary>
/// Contains the GraphQL query for retrieving a Sitecore item without parent, ancestors, or children.
/// More efficient than <see cref="GetItemByPathQuery"/> when tree structure is not needed.
/// </summary>
public static class GetItemFlatQuery
{
    /// <summary>
    /// GraphQL query to retrieve an item by path or ID with all fields.
    /// Does not include parent, ancestors, or children data. All arguments are variables.
    /// </summary>
    public const string Query = @"
query GetItemFlat($path: String!, $language: String!, $idFormat: String) {
  item(path: $path, language: $language) {
    ...ItemData
  }
}

fragment ItemData on Item {
  ...ItemDetails
}

fragment ItemDetails on Item {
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
      jsonValue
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
      targetIds
    }
    ... on LookupField {
      __typename
      id(format: $idFormat)
      name
      targetId(format: $idFormat)
      value
    }
  }
}

fragment ItemDetailsDepth2 on Item {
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
      jsonValue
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
      targetIds
    }
    ... on LookupField {
      __typename
      id(format: $idFormat)
      name
      targetId(format: $idFormat)
      value
    }
  }
}
";
}
