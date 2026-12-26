import { useRef } from "react";
import { Button } from "@/components/ui/button";
import { Upload, Image as ImageIcon, X } from "lucide-react";
import { useI18n } from "@/lib/i18n";
import { Input } from "@/components/ui/input";

interface FeaturedImageUploaderProps {
  imageUrl: string;
  pendingPreview: string | null;
  pendingFileName?: string;
  onUrlChange: (url: string) => void;
  onFileSelected: (file: File) => void;
  onClearPending?: () => void;
  disabled?: boolean;
}

const FeaturedImageUploader = ({
  imageUrl,
  pendingPreview,
  pendingFileName,
  onUrlChange,
  onFileSelected,
  onClearPending,
  disabled,
}: FeaturedImageUploaderProps) => {
  const { t } = useI18n();
  const inputRef = useRef<HTMLInputElement | null>(null);
  const displayUrl = pendingPreview ?? imageUrl;
  const hasImage = Boolean(displayUrl);

  const handleClick = () => inputRef.current?.click();

  const handleChange = (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    if (!file) return;
    onFileSelected(file);
    e.target.value = "";
  };

  return (
    <div className="space-y-3">
      <input
        ref={inputRef}
        type="file"
        accept="image/*"
        className="hidden"
        onChange={handleChange}
        disabled={disabled}
      />

      {hasImage ? (
        <div className="relative aspect-[16/10] overflow-hidden rounded-lg border bg-muted">
          <img
            loading="lazy"
            decoding="async"
            src={displayUrl}
            alt=""
            className="w-full h-full object-cover"
            onError={(e) => ((e.target as HTMLImageElement).src = "/placeholder.svg")}
          />
          {pendingPreview && (
            <span className="absolute top-2 left-2 rounded-full bg-warning-strong px-2.5 py-0.5 text-xs font-medium text-white">
              {t("media.featured.pendingBadge")}
            </span>
          )}
          <div className="absolute inset-x-0 bottom-0 p-2 flex gap-2 bg-gradient-to-t from-black/60 to-transparent">
            <Button
              type="button"
              onClick={handleClick}
              disabled={disabled}
              variant="secondary"
              size="sm"
              className="flex-1"
            >
              <Upload className="w-3.5 h-3.5" />
              {pendingPreview ? t("media.featured.changeAnother") : t("media.featured.change")}
            </Button>
            {pendingPreview && onClearPending && (
              <Button
                type="button"
                onClick={onClearPending}
                disabled={disabled}
                variant="secondary"
                size="sm"
                className="text-danger-strong"
                aria-label={t("media.featured.cancelPending")}
              >
                <X className="w-3.5 h-3.5" />
              </Button>
            )}
          </div>
        </div>
      ) : (
        <button
          type="button"
          onClick={handleClick}
          disabled={disabled}
          className="flex aspect-[16/10] w-full flex-col items-center justify-center gap-2 rounded-lg border-2 border-dashed transition hover:bg-muted/50 disabled:opacity-50"
        >
          <ImageIcon className="w-8 h-8 text-muted-foreground" />
          <span className="text-sm font-semibold">{t("media.featured.empty.title")}</span>
          <span className="text-xs text-muted-foreground">{t("media.featured.uploadRules")}</span>
        </button>
      )}

      {hasImage && (
        <p className="text-xs text-muted-foreground">{t("media.featured.uploadRules")}</p>
      )}

      {pendingFileName && (
        <p className="text-xs text-warning-strong font-medium">
          {t("media.featured.pendingHint").replace("{name}", pendingFileName)}
        </p>
      )}

      <details className="group">
        <summary className="cursor-pointer select-none text-xs text-muted-foreground hover:text-foreground">
          {t("media.url.toggle")}
        </summary>
        <Input
          aria-label={t("a11yUi.mediaUrl")}
          className="mt-2 h-9"
          value={imageUrl}
          onChange={(e) => onUrlChange(e.target.value)}
          placeholder={t("media.url.placeholder")}
        />
      </details>
    </div>
  );
};

export default FeaturedImageUploader;
