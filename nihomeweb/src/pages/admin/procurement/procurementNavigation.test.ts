import { describe, expect, it } from "vitest";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import {
  catalogTabs,
  legacyPurchasingHref,
  purchasingTabHref,
  purchasingTabs,
} from "./procurementNavigation";

describe("procurement navigation", () => {
  it("opens the RFQ tab for an RFQ-only viewer", () => {
    expect(purchasingTabs((permission) => permission === ADMIN_PERMS.procurementRfqs)).toEqual([
      "rfqs",
    ]);
  });

  it.each([
    [ADMIN_PERMS.procurementContractLines, "contracts"],
    [ADMIN_PERMS.procurementRatings, "ratings"],
  ])("keeps %s available alongside Warehouse without BOQ access", (permission, tab) => {
    const tabs = purchasingTabs(
      (code) => code === permission || code === ADMIN_PERMS.procurementWarehouse,
    );
    expect(tabs).toContain(tab);
    expect(tabs).toContain("warehouse");
  });

  it("keeps the legacy default on Contracts and drops its filters on an RFQ fallback", () => {
    const legacy = legacyPurchasingHref("?projectId=4&status=Signed&page=3");
    expect(legacy).toEqual({
      pathname: "/admin/procurement-control/purchasing",
      search: "projectId=4&status=Signed&page=3&tab=contracts",
    });
    expect(purchasingTabHref("rfqs", new URLSearchParams(legacy.search)).search).toBe(
      "projectId=4",
    );
  });

  it.each([
    [ADMIN_PERMS.vendors, "/admin/vendors"],
    [ADMIN_PERMS.equipment, "/admin/equipment"],
  ])("opens the permitted catalog with %s", (permission, path) => {
    expect(catalogTabs.filter((tab) => tab.permission === permission).map((tab) => tab.to)).toEqual(
      [path],
    );
  });

  it("carries project and RFQ parameters to the existing RFQ route", () => {
    const current = new URLSearchParams("projectId=4&sourceTenderId=9&rfqId=12&tab=contracts");
    expect(purchasingTabHref("rfqs", current)).toEqual({
      pathname: "/admin/procurement-control/rfqs",
      search: "projectId=4&sourceTenderId=9&rfqId=12",
    });
  });

  it("drops another tab's filter but keeps the one on an old RFQ link", () => {
    const fromContracts = new URLSearchParams("tab=contracts&status=Signed&page=3");
    expect(purchasingTabHref("rfqs", fromContracts).search).toBe("");
    const oldLink = new URLSearchParams("tab=rfqs&status=Issued&page=3");
    expect(purchasingTabHref("rfqs", oldLink).search).toBe("status=Issued&page=3");
  });
});
