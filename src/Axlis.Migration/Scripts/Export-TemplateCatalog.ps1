<#
    .SYNOPSIS
        Exports Sitecore templates as a template catalog for Axlis.Migration.

    .DESCRIPTION
        Runs in Sitecore PowerShell Extensions. It only reads items and changes nothing in Sitecore.
        Run it as an administrator: items that the user cannot read are missing from the result.
        Load the file with TemplateCatalog.Load and write it with Save to get the final sorting and layout.

    .PARAMETER Root
        The item to start from. The export has all templates in it and below it.

    .PARAMETER AsText
        Returns the JSON text instead of offering it as a download. Use it in remote and scheduled sessions.

    .EXAMPLE
        .\Export-TemplateCatalog.ps1 -Root "master:/sitecore/templates/Project" -AsText
#>
[CmdletBinding()]
param(
    [string]$Root = "master:/sitecore/templates",
    [switch]$AsText
)

$ErrorActionPreference = "Stop"

$templateId = [guid]"ab86861a-6030-46c5-b394-e8f99e8b87db"
$sectionId = [guid]"e269fbb5-3750-427a-9149-7aa950b49301"
$fieldId = [guid]"455a3e98-a627-4b40-8035-e683a0331ac7"

$baseTemplatesField = "{12C33F3F-86C5-43A5-AEB4-5598CEC45116}"
$typeField = "{AB162CC0-DC80-4ABF-8871-998EE5D7BA32}"
$sharedField = "{BE351A73-FCB0-4213-93FA-C302D8AB4F51}"
$unversionedField = "{39847666-389D-409B-95BD-F2016F11EED5}"

# The value that the item itself stores. Without $false, Sitecore can add a value from the standard values,
# which serialized items do not have.
function Get-OwnValue($item, [string]$id) {
    [string]$item.Fields[[Sitecore.Data.ID]::Parse($id)].GetValue($false, $false)
}

$templates = @{}
$sections = @{}
$fields = New-Object System.Collections.Generic.List[object]

$items = @(Get-Item -Path $Root) + @(Get-ChildItem -Path $Root -Recurse)
foreach ($item in $items) {
    # This item can have the template of the item it belongs to. It is not a template or a field.
    if ($item.Name -eq "__Standard Values") { continue }

    switch ($item.TemplateID.Guid) {
        $templateId {
            $baseTemplateIds = @((Get-OwnValue $item $baseTemplatesField) -split "[|\r\n]+" |
                Where-Object { $_.Trim() } |
                ForEach-Object { ([guid]$_.Trim()).ToString("D") })
            $templates[$item.ID.Guid] = @{
                Item = $item
                BaseTemplateIds = [string[]]$baseTemplateIds
                Fields = New-Object System.Collections.Generic.List[object]
            }
        }
        $sectionId { $sections[$item.ID.Guid] = $item }
        $fieldId { $fields.Add($item) }
    }
}

foreach ($field in $fields) {
    $path = $field.Paths.FullPath
    $section = $sections[$field.ParentID.Guid]
    if (-not $section) { throw "'$path': its parent is not a template section in '$Root'." }

    $template = $templates[$section.ParentID.Guid]
    if (-not $template) { throw "'$path': its section is not in a template in '$Root'." }

    $type = Get-OwnValue $field $typeField
    if (-not $type.Trim()) { throw "'$path': the field has no type." }

    $template.Fields.Add([ordered]@{
        id = $field.ID.Guid.ToString("D")
        name = [string]$field.Name
        type = $type
        section = [string]$section.Name
        shared = (Get-OwnValue $field $sharedField) -eq "1"
        unversioned = (Get-OwnValue $field $unversionedField) -eq "1"
    })
}

$catalog = [ordered]@{
    schemaVersion = 1
    templates = [object[]]@($templates.Values | Sort-Object { $_.Item.Paths.FullPath } | ForEach-Object {
        [ordered]@{
            id = $_.Item.ID.Guid.ToString("D")
            name = [string]$_.Item.Name
            path = [string]$_.Item.Paths.FullPath
            baseTemplateIds = [string[]]$_.BaseTemplateIds
            fields = $_.Fields.ToArray()
        }
    })
}

$json = ConvertTo-Json -InputObject $catalog -Depth 6

if ($AsText) {
    $json
}
else {
    Out-Download -InputObject $json -Name "templates.json"
}
