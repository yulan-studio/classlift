CREATE TABLE `organization_settings` (
    `OrganizationSettingsID` INT NOT NULL,
    `OrganizationType` VARCHAR(40) NOT NULL,
    `ProviderSingular` VARCHAR(40) NOT NULL,
    `ProviderPlural` VARCHAR(40) NOT NULL,
    `ParticipantSingular` VARCHAR(40) NOT NULL,
    `ParticipantPlural` VARCHAR(40) NOT NULL,
    `ParticipantsRequireParentSupport` BOOLEAN NOT NULL,
    `CreatedAtUtc` DATETIME(6) NOT NULL,
    `UpdatedAtUtc` DATETIME(6) NOT NULL,

    CONSTRAINT `PK_organization_settings`
        PRIMARY KEY (`OrganizationSettingsID`)
);
