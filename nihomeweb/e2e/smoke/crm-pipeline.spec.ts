import { hardDeleteBusinessRoot } from "../fixtures/hardDelete";
import { approveContractReview, uploadSignedContractScan } from "../fixtures/contracts";
import { test, expect, TEST_USERS, actorId } from "../fixtures/auth";
import { randomUUID } from "node:crypto";
import type { APIRequestContext } from "@playwright/test";
import { createApprovedInvestmentRate, retireInvestmentRate } from "../fixtures/materialRate";
import { passGate1 } from "../fixtures/opportunityGate";
import { submitAndApproveQuote } from "../fixtures/quoteApproval";

/**
 * Full CRM pipeline E2E test: Lead → Customer + Opportunity → Quote → Contract
 *
 * This test verifies the complete sales workflow from initial lead capture
 * to signed contract, including all intermediate states and transitions.
 */

function authed(api: APIRequestContext, token: string) {
  const auth = { Authorization: `Bearer ${token}` };
  return {
    get: (path: string) => api.get(path, { headers: auth }),
    me: actorId(auth),
    headers: auth,
    post: (path: string, data: unknown) => api.post(path, { headers: auth, data }),
    put: (path: string, data: unknown) => api.put(path, { headers: auth, data }),
    patch: (path: string, data: unknown) => api.patch(path, { headers: auth, data }),
    del: (path: string, data?: unknown) => api.delete(path, { headers: auth, data }),
  };
}

test.describe("CRM Pipeline: Lead → Opportunity → Quote → Contract", () => {
  test("complete sales cycle from lead to signed contract", async ({ api, loginAs }) => {
    test.setTimeout(90_000);

    // The salesperson runs the sale (NICON approval matrix: Lập = Sales), so the head of
    // Kinh doanh can approve the contract review step. The head only prepares the price list
    // fixture and cleans up.
    const headToken = await loginAs(TEST_USERS.salesManager);
    const token = await loginAs(TEST_USERS.sale);
    const c = authed(api, token);
    const unique = Date.now().toString();

    // Cleanup IDs to delete at end
    let leadId = 0;
    let customerId = 0;
    let convertedOpportunityId = 0;
    let convertedProjectId = 0;
    let operationalProjectId = 0;
    let opportunityId = 0;
    let quoteId = 0;
    let financePackageId = 0;
    let contractId = 0;
    let investmentRate: Awaited<ReturnType<typeof createApprovedInvestmentRate>> | null = null;

    try {
      // ====== STEP 1: Create Lead ======
      console.log("Step 1: Creating lead...");
      const leadRes = await c.post("/api/leads", {
        ownerUserId: c.me,
        name: `Pipeline Test Lead ${unique}`,
        companyName: `Pipeline Corp ${unique}`,
        phone: `09${unique.slice(-8)}`,
        email: `pipeline-${unique}@test.example`,
        sourceCode: "marketing",
      });
      expect(leadRes.status(), await leadRes.text()).toBe(201);
      const lead = await leadRes.json();
      leadId = lead.id as number;
      expect(lead.status).toBe("New");
      expect(lead.name).toContain("Pipeline Test Lead");

      // ====== STEP 2: Update Lead status to Contacted ======
      console.log("Step 2: Moving lead to Contacted...");
      const leadUpdateRes = await c.put(`/api/leads/${leadId}`, {
        name: lead.name,
        companyName: lead.companyName, // Preserve companyName
        phone: lead.phone,
        sourceCode: "marketing",
        status: "Contacted",
        ownerUserId: lead.ownerUserId,
      });
      expect(leadUpdateRes.status(), await leadUpdateRes.text()).toBe(200);
      const updatedLead = await leadUpdateRes.json();
      expect(updatedLead.status).toBe("Contacted");

      // ====== STEP 3: Convert Lead (auto-creates Customer) ======
      console.log("Step 3: Converting lead (auto-creates customer)...");
      const convertRes = await c.post(`/api/leads/${leadId}/convert`, {
        note: "Customer interested in full package",
        taxId: `01${unique.slice(-8)}`,
        address: "12 Nguyễn Trãi, Hà Nội",
        representativeName: `Pipeline Contact ${unique}`,
      });
      expect(convertRes.status(), await convertRes.text()).toBe(200);
      const convertedLead = await convertRes.json();
      expect(convertedLead.status).toBe("Converted");
      expect(convertedLead.convertedCustomerId).toBeTruthy();
      customerId = convertedLead.convertedCustomerId as number;
      convertedOpportunityId = convertedLead.convertedOpportunityId as number;
      expect(convertedOpportunityId).toBeTruthy();
      const convertedOpportunity = await c.get(`/api/opportunities/${convertedOpportunityId}`);
      expect(convertedOpportunity.status()).toBe(200);
      convertedProjectId = (await convertedOpportunity.json()).operationalProjectId as number;
      expect(convertedProjectId).toBeTruthy();

      // Verify auto-created customer
      const customerRes = await c.get(`/api/customers/${customerId}`);
      expect(customerRes.status()).toBe(200);
      const customer = await customerRes.json();
      expect(customer.name).toBe(`Pipeline Corp ${unique}`); // Uses companyName
      expect(customer.sourceCode).toBe("marketing");

      const projectRes = await c.post("/api/operational-projects", {
        projectManagerUserId: c.me,
        name: `Pipeline Project ${unique}`,
        customerId,
      });
      expect(projectRes.status(), await projectRes.text()).toBe(201);
      operationalProjectId = (await projectRes.json()).id as number;

      // ====== STEP 4: Create Opportunity ======
      console.log("Step 4: Creating opportunity...");
      const opportunityRes = await c.post("/api/opportunities", {
        ownerUserId: c.me,
        name: `Pipeline Deal ${unique}`,
        customerId,
        operationalProjectId,
        estimatedValue: 500_000_000, // 500 million VND
        winProbability: 50,
      });
      expect(opportunityRes.status(), await opportunityRes.text()).toBe(201);
      const opportunity = await opportunityRes.json();
      opportunityId = opportunity.id as number;
      expect(opportunity.stage).toBe("Prospecting"); // Default stage

      // Link opportunity to lead conversion
      const linkRes = await c.put(`/api/leads/${leadId}`, {
        ...updatedLead,
        status: "Converted",
      });
      // Note: Can't update converted lead, but that's OK - the link is informational

      // ====== STEP 5: Move Opportunity through stages ======
      console.log("Step 5: Advancing opportunity stages...");
      passGate1(opportunityId);
      // Prospecting → Qualification
      let oppUpdate = await c.patch(`/api/opportunities/${opportunityId}/stage`, {
        targetStage: "Qualification",
      });
      expect(oppUpdate.status(), await oppUpdate.text()).toBe(200);
      expect((await oppUpdate.json()).stage).toBe("Qualification");

      // Qualification → Proposal
      oppUpdate = await c.patch(`/api/opportunities/${opportunityId}/stage`, {
        targetStage: "Proposal",
      });
      expect(oppUpdate.status(), await oppUpdate.text()).toBe(200);
      expect((await oppUpdate.json()).stage).toBe("Proposal");

      // ====== STEP 6: Create Quote for Opportunity ======
      console.log("Step 6: Creating quote...");
      investmentRate = await createApprovedInvestmentRate(
        api,
        { Authorization: `Bearer ${headToken}` },
        unique,
        3_500_000,
      );
      const quoteRes = await c.post("/api/quotes", {
        opportunityId,
        method: "UnitCost",
        type: "Construction",
        expectedCost: 0,
        areaSqm: 150,
        unitPricePerSqm: 3_500_000, // 3.5M per sqm
        materialRateCatalogId: investmentRate.catalogId,
        pricingEffectiveDate: investmentRate.pricingEffectiveDate,
        packageDescription: `Full construction package for ${customer.name}`,
        discountPercent: 5,
        vatPercent: 8,
        note: "Special discount for first-time customer",
      });
      expect(quoteRes.status(), await quoteRes.text()).toBe(201);
      const quote = await quoteRes.json();
      quoteId = quote.id as number;
      expect(quote.status).toBe("Draft");
      expect(quote.code).toMatch(/^QT-\d{4}-\d+$/); // e.g. QT-2026-0001

      // ====== STEP 7: Submit Quote for Approval ======
      console.log("Step 7: Submitting quote...");
      const approvedQuote = await submitAndApproveQuote(
        api,
        { Authorization: `Bearer ${token}` },
        [
          { Authorization: `Bearer ${await loginAs(TEST_USERS.salesManager)}` },
          { Authorization: `Bearer ${await loginAs(TEST_USERS.bgd)}` },
        ],
        quoteId,
        quote.rowVersion,
      );

      // ====== STEP 8: Approve Quote ======
      console.log("Step 8: Approved by selected approver.");
      expect(approvedQuote.status).toBe("Approved");

      // The same approved Finance dossier gates customer delivery and signing
      // the Upstream contract that uses this quote.
      const optionsResponse = await c.get("/api/work-packages/options");
      expect(optionsResponse.status(), await optionsResponse.text()).toBe(200);
      const options = (await optionsResponse.json()) as {
        departments: { id: number; code: string }[];
        users: { userId: number; roleGroupId: number; roleCode: string; canLead: boolean }[];
      };
      const financeGroup = options.departments.find((group) => group.code === "FINANCE")!;
      // Kinh doanh asks Tài chính for the review; the head of Tài chính leads the package and
      // decides, and a project accountant authors the dossier (approval matrix: author ≠ decider).
      const accountant = options.users.find(
        (user) =>
          user.roleGroupId === financeGroup.id && user.canLead && user.roleCode === "DEPT_HEAD",
      )!;
      const packageResponse = await api.post("/api/work-packages", {
        headers: { Authorization: `Bearer ${token}`, "Idempotency-Key": randomUUID() },
        data: {
          kind: "Project",
          purpose: "FinanceCommercialReview",
          name: `Rà soát tài chính ${quote.code}`,
          operationalProjectId,
          sourceOpportunityId: opportunityId,
          sourceQuoteId: quoteId,
          departmentRoleGroupId: financeGroup.id,
          leadUserId: accountant.userId,
        },
      });
      expect(packageResponse.status(), await packageResponse.text()).toBe(201);
      financePackageId = ((await packageResponse.json()) as { id: number }).id;
      const authorHeaders = {
        Authorization: `Bearer ${await loginAs(TEST_USERS.accountant)}`,
        "Idempotency-Key": randomUUID(),
      };
      const reviewResponse = await api.put(
        `/api/work-packages/${financePackageId}/finance-review`,
        {
          headers: authorHeaders,
          data: {
            contractConditionsReviewed: true,
            paymentTermsReviewed: true,
            guaranteesReviewed: true,
            findings: "Điều khoản thanh toán theo tiến độ đã được rà soát.",
          },
        },
      );
      expect(reviewResponse.status(), await reviewResponse.text()).toBe(200);
      const review = (await reviewResponse.json()) as { rowVersion: string };
      const previewResponse = await api.post(
        `/api/work-packages/${financePackageId}/finance-review/approval-email-preview`,
        { headers: authorHeaders },
      );
      expect(previewResponse.status(), await previewResponse.text()).toBe(200);
      const preview = (await previewResponse.json()) as { previewToken: string };
      const submitResponse = await api.post(
        `/api/work-packages/${financePackageId}/finance-review/submit`,
        {
          headers: { ...authorHeaders, "Idempotency-Key": randomUUID() },
          data: { rowVersion: review.rowVersion, previewToken: preview.previewToken },
        },
      );
      expect(submitResponse.status(), await submitResponse.text()).toBe(200);
      const submittedReview = (await submitResponse.json()) as { rowVersion: string };
      const decisionResponse = await api.post(
        `/api/work-packages/${financePackageId}/finance-review/decision`,
        {
          headers: {
            Authorization: `Bearer ${await loginAs(TEST_USERS.chiefAccountant)}`,
            "Idempotency-Key": randomUUID(),
          },
          data: { approved: true, rowVersion: submittedReview.rowVersion },
        },
      );
      expect(decisionResponse.status(), await decisionResponse.text()).toBe(200);

      // ====== STEP 9: Move Opportunity to Negotiation ======
      console.log("Step 9: Moving opportunity to Negotiation...");
      oppUpdate = await c.patch(`/api/opportunities/${opportunityId}/stage`, {
        targetStage: "Negotiation",
      });
      expect(oppUpdate.status(), await oppUpdate.text()).toBe(200);
      expect((await oppUpdate.json()).stage).toBe("Negotiation");

      // ====== STEP 10: Create Contract from Quote ======
      console.log("Step 10: Creating contract...");
      const startDate = new Date(Date.now() + 7 * 24 * 60 * 60 * 1000).toISOString().split("T")[0]; // +7 days
      const endDate = new Date(Date.now() + 180 * 24 * 60 * 60 * 1000).toISOString().split("T")[0]; // +180 days

      const contractRes = await c.post("/api/contracts", {
        ownerUserId: c.me,
        customerId,
        operationalProjectId,
        opportunityId,
        quoteId,
        direction: "Upstream",
        type: "DesignAndBuild",
        startDate,
        endDate,
        value: approvedQuote.grandTotal,
        scopeOfWork: approvedQuote.packageDescription,
        note: "30% upfront, 40% at foundation, 30% at completion",
      });
      expect(contractRes.status(), await contractRes.text()).toBe(201);
      const contract = await contractRes.json();
      contractId = contract.id as number;
      // Contract may not have code field - check status only
      expect(contract.status).toBe("Draft");

      // ====== STEP 11: Sign Contract (activate) ======
      console.log("Step 11: Signing contract...");
      await uploadSignedContractScan(api, { Authorization: `Bearer ${token}` }, contractId);
      const signRes = await c.post(`/api/contracts/${contractId}/transition`, {
        newStatus: "Signed",
        rowVersion: await approveContractReview(
          api,
          { Authorization: `Bearer ${token}` },
          contractId,
        ),
      });
      expect(signRes.status(), await signRes.text()).toBe(200);
      const signedContract = await signRes.json();
      expect(signedContract.status).toBe("Signed");

      // ====== STEP 12: Mark Opportunity as Won ======
      console.log("Step 12: Marking opportunity as Won...");
      oppUpdate = await c.patch(`/api/opportunities/${opportunityId}/stage`, {
        targetStage: "Won",
        wonQuoteId: quoteId,
      });
      expect(oppUpdate.status(), await oppUpdate.text()).toBe(200);
      expect((await oppUpdate.json()).stage).toBe("Won");

      // ====== VERIFY: Check full pipeline links ======
      console.log("Verifying pipeline links...");

      // The lead keeps its original conversion links.
      const finalLead = await c.get(`/api/leads/${leadId}`);
      expect(finalLead.status()).toBe(200);
      const finalLeadData = await finalLead.json();
      expect(finalLeadData.convertedCustomerId).toBe(customerId);
      expect(finalLeadData.convertedOpportunityId).toBe(convertedOpportunityId);

      // Opportunity should have correct data
      const finalOpp = await c.get(`/api/opportunities/${opportunityId}`);
      expect(finalOpp.status()).toBe(200);
      const finalOppData = await finalOpp.json();
      expect(finalOppData.customerId).toBe(customerId);
      expect(finalOppData.stage).toBe("Won");

      // Quote should link to opportunity
      const finalQuote = await c.get(`/api/quotes/${quoteId}`);
      expect(finalQuote.status()).toBe(200);
      const finalQuoteData = await finalQuote.json();
      expect(finalQuoteData.opportunityId).toBe(opportunityId);
      // Signing the sale contract records that the customer accepted the quote (#509).
      expect(finalQuoteData.status).toBe("CustomerApproved");

      // Contract should link to customer and quote
      const finalContract = await c.get(`/api/contracts/${contractId}`);
      expect(finalContract.status()).toBe(200);
      const finalContractData = await finalContract.json();
      expect(finalContractData.customerId).toBe(customerId);
      expect(finalContractData.quoteId).toBe(quoteId);
      expect(finalContractData.status).toBe("Signed");

      console.log("✓ Full CRM pipeline test completed successfully!");
    } finally {
      const adminHeaders = { Authorization: `Bearer ${await loginAs(TEST_USERS.admin)}` };
      if (contractId)
        await hardDeleteBusinessRoot(api, adminHeaders, `/api/contracts/${contractId}`);
      if (financePackageId) {
        // An open package blocks quote archive. The accepted quote blocks package deletion.
        const path = `/api/work-packages/${financePackageId}`;
        const detail = await api.get(path, { headers: adminHeaders });
        expect(detail.status(), await detail.text()).toBe(200);
        const workPackage = await detail.json();
        const cancelled = await api.put(path, {
          headers: { ...adminHeaders, "Idempotency-Key": randomUUID() },
          data: { name: workPackage.name, status: "Cancelled", rowVersion: workPackage.rowVersion },
        });
        expect(cancelled.status(), await cancelled.text()).toBe(200);
      }
      if (quoteId) await hardDeleteBusinessRoot(api, adminHeaders, `/api/quotes/${quoteId}`);
      if (financePackageId)
        await hardDeleteBusinessRoot(api, adminHeaders, `/api/work-packages/${financePackageId}`);
      if (opportunityId)
        await hardDeleteBusinessRoot(api, adminHeaders, `/api/opportunities/${opportunityId}`);
      if (operationalProjectId)
        await hardDeleteBusinessRoot(
          api,
          adminHeaders,
          `/api/operational-projects/${operationalProjectId}`,
        );
      if (convertedOpportunityId)
        await hardDeleteBusinessRoot(
          api,
          adminHeaders,
          `/api/opportunities/${convertedOpportunityId}`,
        );
      if (convertedProjectId)
        await hardDeleteBusinessRoot(
          api,
          adminHeaders,
          `/api/operational-projects/${convertedProjectId}`,
        );
      if (customerId)
        await hardDeleteBusinessRoot(api, adminHeaders, `/api/customers/${customerId}`);
      if (leadId) await hardDeleteBusinessRoot(api, adminHeaders, `/api/leads/${leadId}`);
      if (investmentRate) {
        await retireInvestmentRate(api, { Authorization: `Bearer ${headToken}` }, investmentRate);
      }
    }
  });

  test("convert lead auto-creates customer when not provided", async ({ api, loginAs }) => {
    const token = await loginAs(TEST_USERS.salesManager);
    const c = authed(api, token);
    const unique = Date.now().toString();

    let leadId = 0;
    let autoCreatedCustomerId = 0;

    try {
      // Create lead with contact info
      const leadRes = await c.post("/api/leads", {
        ownerUserId: c.me,
        name: `Auto-Convert Lead ${unique}`,
        companyName: `Auto Corp ${unique}`,
        phone: `08${unique.slice(-8)}`,
        email: `auto-${unique}@test.example`,
        sourceCode: "marketing",
      });
      expect(leadRes.status()).toBe(201);
      const lead = await leadRes.json();
      leadId = lead.id as number;

      // Convert without providing customerId - should auto-create
      const convertRes = await c.post(`/api/leads/${leadId}/convert`, {
        note: "Auto-create customer test",
        taxId: `02${unique.slice(-8)}`,
        address: "34 Lê Lợi, Hồ Chí Minh",
        representativeName: `Auto Contact ${unique}`,
      });
      expect(convertRes.status(), await convertRes.text()).toBe(200);
      const convertedLead = await convertRes.json();
      expect(convertedLead.status).toBe("Converted");
      expect(convertedLead.convertedCustomerId).toBeTruthy();
      autoCreatedCustomerId = convertedLead.convertedCustomerId as number;

      // Verify customer was created with lead data
      const customerRes = await c.get(`/api/customers/${autoCreatedCustomerId}`);
      expect(customerRes.status()).toBe(200);
      const customer = await customerRes.json();
      expect(customer.name).toBe(`Auto Corp ${unique}`); // Uses companyName
      expect(customer.sourceCode).toBe("marketing");
      // Verify owner is preserved from lead
      expect(customer.ownerUserId).toBeTruthy();

      // Verify primary contact has lead info
      const primaryContact = customer.contacts?.find((c: { isPrimary: boolean }) => c.isPrimary);
      expect(primaryContact).toBeTruthy();
      expect(primaryContact.fullName).toBe(`Auto-Convert Lead ${unique}`);
      expect(primaryContact.phone).toBe(`08${unique.slice(-8)}`);
      expect(primaryContact.email).toBe(`auto-${unique}@test.example`);

      // Unconvert preserves the customer and removes only the clean auto-created opportunity.
      const revertRes = await c.post(`/api/leads/${leadId}/unconvert`, {});
      expect(revertRes.status(), await revertRes.text()).toBe(200);
      const revertBody = await revertRes.json();
      expect(revertBody.outcome).toBe("DeletedOpportunity");
      expect(revertBody.keptCustomerId).toBe(autoCreatedCustomerId);
      const revertedLead = revertBody.lead;
      expect(revertedLead.status).toBe("Interested");
      expect(revertedLead.convertedCustomerId).toBeNull();

      const preservedCustomerRes = await c.get(`/api/customers/${autoCreatedCustomerId}`);
      expect(preservedCustomerRes.status()).toBe(200);
      await hardDeleteBusinessRoot(api, c.headers, `/api/customers/${autoCreatedCustomerId}`);
      autoCreatedCustomerId = 0; // Mark as already deleted

      console.log("✓ Auto-create customer from lead test passed!");
    } finally {
      if (autoCreatedCustomerId)
        await hardDeleteBusinessRoot(api, c.headers, `/api/customers/${autoCreatedCustomerId}`);
      if (leadId) await hardDeleteBusinessRoot(api, c.headers, `/api/leads/${leadId}`);
    }
  });

  test("lost opportunity flow with required reason", async ({ api, loginAs }) => {
    const token = await loginAs(TEST_USERS.salesManager);
    const c = authed(api, token);
    const unique = Date.now().toString();

    let customerId = 0;
    let opportunityId = 0;

    try {
      // Create customer
      const customerRes = await c.post("/api/customers", {
        ownerUserId: c.me,
        type: "Individual",
        name: `Lost Test Customer ${unique}`,
        sourceCode: "marketing",
        primaryContact: {
          fullName: "Lost Contact",
          phone: `08${unique.slice(-8)}`,
          email: `lost-${unique}@test.example`,
          isPrimary: true,
        },
      });
      expect(customerRes.status()).toBe(201);
      customerId = (await customerRes.json()).id as number;

      // Create opportunity
      const oppRes = await c.post("/api/opportunities", {
        ownerUserId: c.me,
        name: `Lost Deal ${unique}`,
        customerId,
        estimatedValue: 100_000_000,
        winProbability: 30,
      });
      expect(oppRes.status()).toBe(201);
      opportunityId = (await oppRes.json()).id as number;

      // Try to mark as Lost without reason - should fail
      const lostNoReason = await c.patch(`/api/opportunities/${opportunityId}/stage`, {
        targetStage: "Lost",
      });
      expect(lostNoReason.status()).toBe(400);

      // Mark as Lost with reason - should succeed
      const lostWithReason = await c.patch(`/api/opportunities/${opportunityId}/stage`, {
        targetStage: "Lost",
        lostReasonCode: "price",
        lostNote: "Customer found cheaper alternative",
      });
      expect(lostWithReason.status()).toBe(200);
      const lostOpp = await lostWithReason.json();
      expect(lostOpp.stage).toBe("Lost");
      expect(lostOpp.lostReasonCode).toBe("price");
    } finally {
      if (opportunityId)
        await hardDeleteBusinessRoot(api, c.headers, `/api/opportunities/${opportunityId}`);
      if (customerId) await hardDeleteBusinessRoot(api, c.headers, `/api/customers/${customerId}`);
    }
  });

  test("SALE role cannot access other owners' pipeline data", async ({ api, loginAs }) => {
    const managerToken = await loginAs(TEST_USERS.salesManager);
    const saleToken = await loginAs(TEST_USERS.sale);
    const manager = authed(api, managerToken);
    const sale = authed(api, saleToken);
    const unique = Date.now().toString();

    let customerId = 0;
    let opportunityId = 0;

    try {
      // Manager creates customer and opportunity
      const customerRes = await manager.post("/api/customers", {
        ownerUserId: manager.me,
        type: "Individual",
        name: `RBAC Test Customer ${unique}`,
        sourceCode: "marketing",
        primaryContact: {
          fullName: "RBAC Contact",
          phone: `07${unique.slice(-8)}`,
          email: `rbac-${unique}@test.example`,
          isPrimary: true,
        },
      });
      expect(customerRes.status()).toBe(201);
      customerId = (await customerRes.json()).id as number;

      const oppRes = await manager.post("/api/opportunities", {
        ownerUserId: manager.me,
        name: `RBAC Deal ${unique}`,
        customerId,
        estimatedValue: 200_000_000,
        winProbability: 40,
      });
      expect(oppRes.status()).toBe(201);
      opportunityId = (await oppRes.json()).id as number;

      // SALE should NOT see manager's opportunity
      const saleGet = await sale.get(`/api/opportunities/${opportunityId}`);
      expect(saleGet.status()).toBe(404); // Hidden, not forbidden

      // SALE list should not include it
      const saleList = await sale.get("/api/opportunities?pageSize=100");
      expect(saleList.status()).toBe(200);
      const items = (await saleList.json()).items as Array<{ id: number }>;
      expect(items.some((o) => o.id === opportunityId)).toBe(false);
    } finally {
      if (opportunityId)
        await hardDeleteBusinessRoot(api, manager.headers, `/api/opportunities/${opportunityId}`);
      if (customerId)
        await hardDeleteBusinessRoot(api, manager.headers, `/api/customers/${customerId}`);
    }
  });
});
