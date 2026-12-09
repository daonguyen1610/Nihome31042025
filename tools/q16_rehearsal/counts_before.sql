-- Q-16 rehearsal, step 1. Read-only. Run on the restored copy BEFORE the migrations; save the output.
-- Row count of each of the six construction record tables.
SELECT 'construction_tasks' AS TableName, COUNT(*) AS Total FROM construction_tasks
UNION ALL SELECT 'site_diaries', COUNT(*) FROM site_diaries
UNION ALL SELECT 'punch_items', COUNT(*) FROM punch_items
UNION ALL SELECT 'acceptance_records', COUNT(*) FROM acceptance_records
UNION ALL SELECT 'as_built_documents', COUNT(*) FROM as_built_documents
UNION ALL SELECT 'handover_records', COUNT(*) FROM handover_records
UNION ALL SELECT 'design_projects', COUNT(*) FROM design_projects
UNION ALL SELECT 'design_projects without a Project', COUNT(*) FROM design_projects WHERE OperationalProjectId IS NULL;
