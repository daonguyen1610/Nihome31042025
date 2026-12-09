-- Q-16 rehearsal, step 3. Read-only. Run on the restored copy AFTER all four Q-16 migrations.
-- Compare the first block with counts_before.sql: every row count must be the same.
-- The second block must return 0 for every line.
SELECT 'construction_tasks' AS TableName, COUNT(*) AS Total FROM construction_tasks
UNION ALL SELECT 'site_diaries', COUNT(*) FROM site_diaries
UNION ALL SELECT 'punch_items', COUNT(*) FROM punch_items
UNION ALL SELECT 'acceptance_records', COUNT(*) FROM acceptance_records
UNION ALL SELECT 'as_built_documents', COUNT(*) FROM as_built_documents
UNION ALL SELECT 'handover_records', COUNT(*) FROM handover_records
UNION ALL SELECT 'design_projects', COUNT(*) FROM design_projects
UNION ALL SELECT 'design_projects without a Project', COUNT(*) FROM design_projects WHERE OperationalProjectId IS NULL;

-- Rows without a Project, and rows whose source dossier belongs to another Project.
SELECT 'construction_tasks missing Project' AS Violation, COUNT(*) AS Total FROM construction_tasks WHERE OperationalProjectId IS NULL
UNION ALL SELECT 'site_diaries missing Project', COUNT(*) FROM site_diaries WHERE OperationalProjectId IS NULL
UNION ALL SELECT 'punch_items missing Project', COUNT(*) FROM punch_items WHERE OperationalProjectId IS NULL
UNION ALL SELECT 'acceptance_records missing Project', COUNT(*) FROM acceptance_records WHERE OperationalProjectId IS NULL
UNION ALL SELECT 'as_built_documents missing Project', COUNT(*) FROM as_built_documents WHERE OperationalProjectId IS NULL
UNION ALL SELECT 'handover_records missing Project', COUNT(*) FROM handover_records WHERE OperationalProjectId IS NULL
UNION ALL SELECT 'construction_tasks dossier in another Project', COUNT(*) FROM construction_tasks r
  JOIN design_projects d ON d.Id = r.DesignProjectId WHERE d.OperationalProjectId <> r.OperationalProjectId
UNION ALL SELECT 'site_diaries dossier in another Project', COUNT(*) FROM site_diaries r
  JOIN design_projects d ON d.Id = r.DesignProjectId WHERE d.OperationalProjectId <> r.OperationalProjectId
UNION ALL SELECT 'punch_items dossier in another Project', COUNT(*) FROM punch_items r
  JOIN design_projects d ON d.Id = r.DesignProjectId WHERE d.OperationalProjectId <> r.OperationalProjectId
UNION ALL SELECT 'acceptance_records dossier in another Project', COUNT(*) FROM acceptance_records r
  JOIN design_projects d ON d.Id = r.DesignProjectId WHERE d.OperationalProjectId <> r.OperationalProjectId
UNION ALL SELECT 'as_built_documents dossier in another Project', COUNT(*) FROM as_built_documents r
  JOIN design_projects d ON d.Id = r.DesignProjectId WHERE d.OperationalProjectId <> r.OperationalProjectId
UNION ALL SELECT 'handover_records dossier in another Project', COUNT(*) FROM handover_records r
  JOIN design_projects d ON d.Id = r.DesignProjectId WHERE d.OperationalProjectId <> r.OperationalProjectId
UNION ALL SELECT 'Projects with more than one handover', COUNT(*) FROM
  (SELECT OperationalProjectId FROM handover_records GROUP BY OperationalProjectId HAVING COUNT(*) > 1) x;
