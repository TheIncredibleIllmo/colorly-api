# Entity Relationship Diagram

Authoritative, annotated version (with the `Users`/auth note) lives in [schema.md](../database/schema.md) — this file is the standalone diagram for quick reference. Comments, notifications and public recipes were removed (pendings #49); `USER_FAVORITES` now points at paints. `USER_PAINT_INVENTORY` is the user's Existences (pendings #50).

```mermaid
erDiagram
    USERS ||--o{ CATALOG_IMPORTS : starts
    CATALOG_IMPORTS ||--o{ CATALOG_IMPORT_ROWS : has
    BRANDS ||--o{ PAINTS : "manufactures"
    PAINTS ||--o{ RECIPE_INGREDIENTS : contains
    PAINTS ||--o{ PAINT_EQUIVALENCIES : "source_of"
    PAINTS ||--o{ PAINT_EQUIVALENCIES : "equivalent_to"
    PAINTS ||--o{ USER_FAVORITES : "favorited_by"
    USERS ||--o{ PAINT_RECIPES : creates
    PAINT_RECIPES ||--o{ RECIPE_INGREDIENTS : "has"
    USERS ||--o{ USER_FAVORITES : has
    PAINTS ||--o{ USER_PAINT_INVENTORY : "owned_as"
    PAINTS ||--o{ PAINT_PACKAGES : "sold_in"
    USERS ||--o{ USER_PAINT_INVENTORY : owns
    USERS ||--o{ SHOPPING_LIST_ITEMS : "wants to buy"
    PAINTS ||--o{ SHOPPING_LIST_ITEMS : "to buy"
    USERS ||--o{ PROJECTS : paints
    PROJECTS ||--o{ PROJECT_STEPS : has
    PROJECTS ||--o{ PROJECT_PHOTOS : has
    PROJECT_PHOTOS ||--o{ PROJECT_PHOTO_COLORS : "colors picked on"
    PAINTS |o--o{ PROJECT_PHOTO_COLORS : "chosen for"
    PAINTS ||--o{ PROJECT_STEPS : "used in"
    PAINT_RECIPES ||--o{ PROJECT_STEPS : "used in"

    BRANDS {
        int Id PK
        string Name
        string Slug
        string LogoUrl
        bit IsActive
        datetime CreatedAt
        bit IsDeleted
    }

    PAINT_PACKAGES {
        int Id PK
        int PaintId FK
        decimal VolumeMl "ml, null when unknown"
        string PackageCode "printed on this bottle, if not the paint's"
        string PackageCodeNormalized
        string Barcode "unique when present"
        bit BarcodeDerived "computed by the import"
    }

    PAINTS {
        int Id PK
        int BrandId FK
        string BrandCode
        string BrandCodeNormalized
        string Name
        string Category
        string Finish
        string ColorFamily "computed from LAB"
        int RgbR
        int RgbG
        int RgbB
        decimal LabL
        decimal LabA
        decimal LabB
        string HexCode
        int ReleasedYear
        bit IsDiscontinued
        int Position
        nvarchar CreatedBy FK
        datetime CreatedAt
        nvarchar UpdatedBy FK
        datetime UpdatedAt
        bit IsDeleted
    }

    PAINT_EQUIVALENCIES {
        int Id PK
        int SourcePaintId FK
        int EquivalentPaintId FK
        decimal DeltaE
        string ConversionNotes
        datetime CreatedAt
    }

    USERS {
        nvarchar Id PK
        string Username
        string Email
        string PreferredLocale
        string AvatarPath
        nvarchar CreatedBy FK
        datetime CreatedAt
        nvarchar UpdatedBy FK
        datetime UpdatedAt
        bit IsDeleted
    }

    PAINT_RECIPES {
        int Id PK
        nvarchar UserId FK
        string Name
        string Description
        datetime CreatedAt
        datetime UpdatedAt
        bit IsDeleted
    }

    RECIPE_INGREDIENTS {
        int Id PK
        int RecipeId FK
        int PaintId FK
        decimal Ratio
        int Order
    }

    USER_FAVORITES {
        nvarchar UserId FK
        int PaintId FK
        datetime SavedAt
    }

    USER_PAINT_INVENTORY {
        nvarchar UserId FK
        int PaintId FK
        datetime AddedAt
    }

    CATALOG_IMPORTS {
        int Id PK
        string FileName
        int TotalRows
        nvarchar CreatedBy FK
        datetime CreatedAt
    }

    SHOPPING_LIST_ITEMS {
        nvarchar UserId PK
        int PaintId PK
        int Quantity
        datetime AddedAt
    }

    PROJECTS {
        int Id PK
        nvarchar UserId FK
        string Name
        string Notes
        bit IsDeleted
    }

    PROJECT_STEPS {
        int Id PK
        int ProjectId FK
        int Order
        string Stage
        int PaintId FK "a paint or a recipe, or neither"
        int RecipeId FK
        string Note
        bit IsDone
    }

    PROJECT_PHOTOS {
        int Id PK
        int ProjectId FK
        string BlobName "the picture is in private Blob Storage"
        int Width
        int Height
        datetime CreatedAt
    }

    PROJECT_PHOTO_COLORS {
        int PhotoId PK
        int Order PK
        decimal X "0 to 1 of the width"
        decimal Y "0 to 1 of the height"
        string HexCode
        int PaintId FK "optional"
    }

    CATALOG_IMPORT_ROWS {
        int ImportId FK
        int RowNumber
        string BrandName
        string PaintName
        string Error
    }
```
