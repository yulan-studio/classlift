-- Add the three-state CourseStatus field to the tenant database.
-- Run this script against the tenant database, not classlift_platform.

START TRANSACTION;

ALTER TABLE courses
    ADD COLUMN CourseStatus VARCHAR(20) NOT NULL DEFAULT 'Active';

-- Preserve the existing Active/Inactive meaning when initializing the new field.
UPDATE courses
SET CourseStatus = CASE
    WHEN IsActive = 1 THEN 'Active'
    ELSE 'Inactive'
END;

COMMIT;

-- Verification
SELECT CourseID, Title, CourseType, IsActive, CourseStatus
FROM courses
ORDER BY CourseID;
