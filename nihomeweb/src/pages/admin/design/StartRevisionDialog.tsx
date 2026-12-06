import { useEffect, useState } from "react";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Label } from "@/components/ui/label";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { Textarea } from "@/components/ui/textarea";
import { useUiError } from "@/hooks/useUiError";
import { translateError, useI18n } from "@/lib/i18n";
import { adminApi, type MasterDataOption, type ShopDrawingResponse } from "@/services/adminApi";

// Starts a new Rev of a released drawing: the released one stays in force on site until the new Rev is released.
export function StartRevisionDialog({
  drawing,
  onClose,
  onStarted,
}: {
  drawing: ShopDrawingResponse;
  onClose: () => void;
  onStarted: () => void;
}) {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const [reasons, setReasons] = useState<MasterDataOption[]>([]);
  const [reasonCode, setReasonCode] = useState("");
  const [note, setNote] = useState("");
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let active = true;
    adminApi
      .getMasterDataOptions("drawing_revision_reason", lang)
      .then(({ data }) => {
        if (active) setReasons((data ?? []).filter((option) => option.isActive));
      })
      .catch((err) => {
        if (active) setError(translateError(t, uiError(err)));
      });
    return () => {
      active = false;
    };
  }, [lang, t, uiError]);

  const submit = async () => {
    if (!reasonCode) return setError(t("shopDrawing.rev.reasonRequired"));
    if (!note.trim()) return setError(t("shopDrawing.rev.noteRequired"));
    setSaving(true);
    setError(null);
    try {
      await adminApi.createShopDrawingRevision(drawing.id, { reasonCode, note: note.trim() });
      onStarted();
    } catch (err) {
      setError(translateError(t, uiError(err)));
    } finally {
      setSaving(false);
    }
  };

  return (
    <Dialog open onOpenChange={(open) => (!open && !saving ? onClose() : undefined)}>
      <DialogContent className="max-w-lg" data-testid="shop-drawing-rev-dialog">
        <DialogHeader>
          <DialogTitle>{t("shopDrawing.rev.title", { code: drawing.drawingCode })}</DialogTitle>
          <DialogDescription>{t("shopDrawing.rev.help")}</DialogDescription>
        </DialogHeader>
        <div className="space-y-3">
          <div className="space-y-1">
            <Label htmlFor="shop-rev-reason">{t("shopDrawing.rev.reason")} *</Label>
            <Select value={reasonCode} onValueChange={setReasonCode} disabled={saving}>
              <SelectTrigger id="shop-rev-reason" data-testid="shop-drawing-rev-reason">
                <SelectValue placeholder={t("shopDrawing.rev.reasonPlaceholder")} />
              </SelectTrigger>
              <SelectContent>
                {reasons.map((option) => (
                  <SelectItem key={option.code} value={option.code}>
                    {option.name}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>
          <div className="space-y-1">
            <Label htmlFor="shop-rev-note">{t("shopDrawing.rev.note")} *</Label>
            <Textarea
              id="shop-rev-note"
              value={note}
              maxLength={2000}
              rows={4}
              disabled={saving}
              onChange={(event) => setNote(event.target.value)}
              placeholder={t("shopDrawing.rev.notePlaceholder")}
            />
          </div>
          {error && (
            <p role="alert" className="text-sm text-destructive">
              {error}
            </p>
          )}
        </div>
        <DialogFooter>
          <Button type="button" variant="outline" disabled={saving} onClick={onClose}>
            {t("common.cancel")}
          </Button>
          <Button
            type="button"
            disabled={saving}
            onClick={() => void submit()}
            data-testid="shop-drawing-rev-submit"
          >
            {saving ? t("common.saving") : t("shopDrawing.rev.submit")}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
