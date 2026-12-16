import { STATUS_TONE_CLASSES } from "@/components/admin/StatusPill";
import type {
  BasicDesignDocStatus,
  DesignProjectStage,
  DesignProjectStatus,
  IfcReleaseStatus,
  ShopDrawingStatus,
} from "@/services/adminApi";

/**
 * Shared Design module status and stage pill classes mapped to DESIGN.md tones.
 */
export const DESIGN_STAGE_BADGE: Record<DesignProjectStage, string> = {
  Concept: STATUS_TONE_CLASSES.info,
  BasicDesign: STATUS_TONE_CLASSES.info,
  ShopDrawing: STATUS_TONE_CLASSES.info,
  Completed: STATUS_TONE_CLASSES.success,
};

export const DESIGN_STATUS_BADGE: Record<DesignProjectStatus, string> = {
  Active: STATUS_TONE_CLASSES.success,
  OnHold: STATUS_TONE_CLASSES.warning,
  Completed: STATUS_TONE_CLASSES.neutral,
  Cancelled: STATUS_TONE_CLASSES.danger,
};

export const BASIC_DESIGN_STATUS_BADGE: Record<BasicDesignDocStatus, string> = {
  InProgress: STATUS_TONE_CLASSES.info,
  SubmittedForReview: STATUS_TONE_CLASSES.warning,
  InternallyApproved: STATUS_TONE_CLASSES.success,
  SubmittedForPermit: STATUS_TONE_CLASSES.info,
  PermitApproved: STATUS_TONE_CLASSES.success,
  Rejected: STATUS_TONE_CLASSES.danger,
  Cancelled: STATUS_TONE_CLASSES.neutral,
};

export const SHOP_DRAWING_STATUS_BADGE: Record<ShopDrawingStatus, string> = {
  Drafting: STATUS_TONE_CLASSES.info,
  InReview: STATUS_TONE_CLASSES.warning,
  Approved: STATUS_TONE_CLASSES.success,
  PendingIfc: STATUS_TONE_CLASSES.warning,
  Released: STATUS_TONE_CLASSES.success,
  Rejected: STATUS_TONE_CLASSES.danger,
  Cancelled: STATUS_TONE_CLASSES.neutral,
};

export const IFC_RELEASE_STATUS_BADGE: Record<IfcReleaseStatus, string> = {
  Draft: STATUS_TONE_CLASSES.neutral,
  PendingCheck: STATUS_TONE_CLASSES.warning,
  PendingApproval: STATUS_TONE_CLASSES.warning,
  Released: STATUS_TONE_CLASSES.success,
  Cancelled: STATUS_TONE_CLASSES.danger,
};
