namespace NihomeBackend.Data;

internal static class MaterialSampleLinesBackfill
{
    // EXEC delays compilation, so an idempotent script can be replayed after the old columns are gone.
    internal static string Up => Deferred(UpSql);
    internal static string DownGuard => Deferred(DownGuardSql);
    internal static string Down => Deferred(DownSql);

    private static string Deferred(string sql) => $"EXEC(N'{sql.Replace("'", "''")}')";

    // Both copies run while the old and new columns coexist, with the BOQ key named ProjectBoqLineId.
    private const string UpSql = """
        SELECT Id, MaterialSampleId, ProjectBoqLineId INTO #OriginalLinks FROM material_sample_boq_lines;

        INSERT INTO material_sample_lines
            (material_sample_id, line_number, name, specification, brand, origin, supplier, usage_location,
             contract_start_date, planned_submit_date)
        SELECT Id, 1, Name, Specification, Brand, Origin, Supplier, UsageLocation, ContractStartDate, PlannedSubmitDate
        FROM material_samples;

        UPDATE b SET material_sample_line_id = l.id
        FROM material_sample_boq_lines b
        JOIN material_sample_lines l ON l.material_sample_id = b.MaterialSampleId;

        INSERT INTO material_sample_round_lines
            (round_id, line_number, name, specification, brand, origin, supplier, usage_location,
             contract_start_date, planned_submit_date, boq_item_codes, result, result_comment)
        SELECT Id, 1, Name, Specification, Brand, Origin, Supplier, UsageLocation, ContractStartDate, PlannedSubmitDate,
               BoqItemCodes, Result, ResultComment
        FROM material_sample_rounds;

        IF EXISTS (SELECT 1 FROM material_sample_lines
                   WHERE line_number <> 1 OR material_code IS NOT NULL OR note IS NOT NULL)
            OR EXISTS (SELECT 1 FROM material_sample_round_lines
                       WHERE line_number <> 1 OR material_code IS NOT NULL OR note IS NOT NULL)
            THROW 51000, 'Unexpected initial sample line number, code or note.', 1;

        """ + Verify;

    private const string DownGuardSql = """
        IF EXISTS (SELECT material_sample_id FROM material_sample_lines GROUP BY material_sample_id HAVING COUNT(*) > 1)
            THROW 51001, 'Cannot downgrade a slip with multiple materials.', 1;
        IF EXISTS (SELECT round_id FROM material_sample_round_lines GROUP BY round_id HAVING COUNT(*) > 1)
            THROW 51002, 'Cannot downgrade a round with multiple materials.', 1;
        IF EXISTS (SELECT 1 FROM material_sample_lines
                   WHERE line_number <> 1 OR material_code IS NOT NULL OR note IS NOT NULL)
            OR EXISTS (SELECT 1 FROM material_sample_round_lines
                       WHERE line_number <> 1 OR material_code IS NOT NULL OR note IS NOT NULL)
            THROW 51006, 'Cannot downgrade material codes, notes or line numbers.', 1;
        """;

    private const string DownSql = """
        SELECT b.Id, l.material_sample_id AS MaterialSampleId, b.ProjectBoqLineId INTO #OriginalLinks
        FROM material_sample_boq_lines b
        JOIN material_sample_lines l ON l.id = b.material_sample_line_id;

        UPDATE s SET Name = l.name, Specification = l.specification, Brand = l.brand, Origin = l.origin,
            Supplier = l.supplier, UsageLocation = l.usage_location, ContractStartDate = l.contract_start_date,
            PlannedSubmitDate = l.planned_submit_date
        FROM material_samples s JOIN material_sample_lines l ON l.material_sample_id = s.Id;

        UPDATE b SET MaterialSampleId = l.material_sample_id
        FROM material_sample_boq_lines b JOIN material_sample_lines l ON l.id = b.material_sample_line_id;

        UPDATE r SET Name = l.name, Specification = l.specification, Brand = l.brand, Origin = l.origin,
            Supplier = l.supplier, UsageLocation = l.usage_location, ContractStartDate = l.contract_start_date,
            PlannedSubmitDate = l.planned_submit_date, BoqItemCodes = l.boq_item_codes, ResultComment = l.result_comment
        FROM material_sample_rounds r JOIN material_sample_round_lines l ON l.round_id = r.Id;

        """ + Verify;

    // EXCEPT treats two nulls as equal. Binary values preserve case, accents and trailing spaces.
    private const string Verify = """
        IF (SELECT COUNT_BIG(*) FROM material_samples) <> (SELECT COUNT_BIG(*) FROM material_sample_lines)
            OR EXISTS (
                SELECT 1 FROM material_samples p
                FULL JOIN material_sample_lines l ON l.material_sample_id = p.Id
                WHERE p.Id IS NULL OR l.id IS NULL OR EXISTS (
                    SELECT CONVERT(varbinary(max), p.Name), CONVERT(varbinary(max), p.Specification),
                           CONVERT(varbinary(max), p.Brand), CONVERT(varbinary(max), p.Origin),
                           CONVERT(varbinary(max), p.Supplier), CONVERT(varbinary(max), p.UsageLocation),
                           p.ContractStartDate, p.PlannedSubmitDate
                    EXCEPT
                    SELECT CONVERT(varbinary(max), l.name), CONVERT(varbinary(max), l.specification),
                           CONVERT(varbinary(max), l.brand), CONVERT(varbinary(max), l.origin),
                           CONVERT(varbinary(max), l.supplier), CONVERT(varbinary(max), l.usage_location),
                           l.contract_start_date, l.planned_submit_date
                )
            )
            THROW 51003, 'Mismatch between material_samples and material_sample_lines.', 1;

        IF (SELECT COUNT_BIG(*) FROM material_sample_rounds) <> (SELECT COUNT_BIG(*) FROM material_sample_round_lines)
            OR EXISTS (
                SELECT 1 FROM material_sample_rounds p
                FULL JOIN material_sample_round_lines l ON l.round_id = p.Id
                WHERE p.Id IS NULL OR l.id IS NULL OR EXISTS (
                    SELECT CONVERT(varbinary(max), p.Name), CONVERT(varbinary(max), p.Specification),
                           CONVERT(varbinary(max), p.Brand), CONVERT(varbinary(max), p.Origin),
                           CONVERT(varbinary(max), p.Supplier), CONVERT(varbinary(max), p.UsageLocation),
                           p.ContractStartDate, p.PlannedSubmitDate,
                           CONVERT(varbinary(max), p.BoqItemCodes), CONVERT(varbinary(max), p.Result),
                           CONVERT(varbinary(max), p.ResultComment)
                    EXCEPT
                    SELECT CONVERT(varbinary(max), l.name), CONVERT(varbinary(max), l.specification),
                           CONVERT(varbinary(max), l.brand), CONVERT(varbinary(max), l.origin),
                           CONVERT(varbinary(max), l.supplier), CONVERT(varbinary(max), l.usage_location),
                           l.contract_start_date, l.planned_submit_date,
                           CONVERT(varbinary(max), l.boq_item_codes), CONVERT(varbinary(max), l.result),
                           CONVERT(varbinary(max), l.result_comment)
                )
            )
            THROW 51004, 'Mismatch between material_sample_rounds and material_sample_round_lines.', 1;

        IF (SELECT COUNT_BIG(*) FROM #OriginalLinks) <> (SELECT COUNT_BIG(*) FROM material_sample_boq_lines)
            OR EXISTS (
                SELECT 1 FROM #OriginalLinks o
                FULL JOIN material_sample_boq_lines b ON b.Id = o.Id AND b.ProjectBoqLineId = o.ProjectBoqLineId
                    AND b.MaterialSampleId = o.MaterialSampleId
                LEFT JOIN material_sample_lines l ON l.id = b.material_sample_line_id
                    AND l.material_sample_id = o.MaterialSampleId
                WHERE o.Id IS NULL OR b.Id IS NULL OR l.id IS NULL
            )
            THROW 51005, 'Material sample BOQ links do not match.', 1;

        DROP TABLE #OriginalLinks;
        """;
}
