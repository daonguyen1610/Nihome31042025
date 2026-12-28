# Reference systems for NICON business questions

Used by the decision step in `CLAUDE.md` (Delegated business decisions). NICON's own sources come first. These systems fill what they leave open.

Procore is the overall reference. Then read the specialist system for the question:

- Autodesk Build and Aconex: drawings and documents.
- Primavera P6: schedules.
- Fieldwire: site work on a phone.
- FastCons: how a Vietnamese product organizes a contractor's work.

## What a source can and cannot settle

- A vendor's documentation shows how that product works: who acts, which states a record goes through, how data links. It does not say what NICON wants. Compare with NICON's decided workflow and permissions.
- FastCons shows monthly and cumulative output reporting. Power BI shows drilling from a total to its records. Each NICON KPI still needs its own formula and data source settled.
- RICS NRM 2 rests mainly on UK practice. Use it to compare how BOQ data is organized, then check against NICON's workbooks.
- A legal rule in the software cites the document, article, effective date and scope.
- Google's developer documentation is the source for Drive API behavior.

## By NICON module

| Area | What to look at | Pages |
|---|---|---|
| CRM, quotes, tendering | Odoo links an opportunity to its quote. BuildingConnected normalizes bid lines so price, scope and items compare across bidders. | Odoo "Create quotations", BuildingConnected "Bid Leveling" |
| BOQ, budget, variations | Procore separates the original budget, change events and budget changes. Unifier links each contract line to changes and payment dossiers. | Procore "Budget", Procore "Change Events", Unifier "Cost Transactions" |
| Procurement, RFQ, bid comparison | Odoo sends one request for quotation to several suppliers, compares by line and confirms the purchase order. | Odoo "Requests for Quotation", Odoo "Call for Tenders" |
| Design, drawing approval, document control | Autodesk Docs runs stepped file approval. Aconex keeps the document register, versions and the issue trail between parties. | Autodesk Docs "Approval Workflows", Aconex "Managing Documents" |
| Schedule, WBS, baseline | How milestones, dependencies and the critical path are kept, and how progress is compared with a saved baseline. | Microsoft Project "Baseline", Microsoft Project "Critical Path", Oracle P6 "Creating Baselines" |
| Construction, QA/QC, daily log, punch list | Procore records the daily log and assigns open items. Fieldwire pins a defect on a drawing, attaches photos and uses checklists on site. | Procore "Daily Log", Procore "Punch List Workflow", Fieldwire "Inspections" |
| As-built and handover | How Autodesk assembles a handover package. Its As-built Export is retired (no new exports; removal on 15 May 2027), so do not use it. | Autodesk ["Assemble Handover Package with Forma Build"](https://help.autodesk.com/cloudhelp/ENU/Docs-Admin/files/project-administration/handover/use-handover/assemble-package/Handover_Assemble_Package_Build.html), ["Handover"](https://help.autodesk.com/cloudhelp/ENU/Docs-Admin/files/project-administration/Handover.html) |
| Management reports and KPI | FastCons has a Vietnamese report on assigned work output. Power BI drills from a total down to its records. | FastCons "Sản lượng giao thầu", Power BI "Drillthrough" |

## Standards, law and integration

- Quantity takeoff and BOQ structure: RICS NRM 2 ("New Rules of Measurement") for work grouping, units and measurement rules. For an import, also compare with NICON's workbooks in [docs/Nicon/BOQ](../../docs/Nicon/BOQ).
- BIM and document management: buildingSMART IFC for models and BCF for issue exchange. The IMI Framework resources describe the ISO 19650 information flow and common data environment.
- Vietnamese construction law: read the text on the Government legal document portal (Cổng văn bản Chính phủ) and check it is in force for the works type, when a permit, commencement, acceptance or dossier condition is at stake.
- Google Drive: Google's Drive API pages on sharing and on resumable uploads.

## How to ask

Look up one concrete situation. Example: "Actual quantity exceeds the approved BOQ. What happens?" Read how Procore records the variation and how Unifier links the change to the contract line and the payment dossier. Then compare with NICON and settle when to warn or block, who approves, and what evidence is kept. Write the decision into the module spec, so development and testing use one rule.
