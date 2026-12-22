import { ReactNode } from "react";
import { cn } from "@/lib/utils";

interface PageHeaderProps {
  title: string;
  description?: string;
  children?: ReactNode;
  className?: string;
}

const PageHeader = ({ title, description, children, className }: PageHeaderProps) => (
  <section
    className={cn("pt-28 lg:pt-36 pb-8 lg:pb-12 bg-surface border-b border-border", className)}
  >
    <div className="container-custom">
      <div className="grid gap-4 lg:grid-cols-2 lg:items-end lg:gap-12">
        <h1 className="font-display text-4xl md:text-5xl lg:text-6xl font-bold leading-tight tracking-tight text-balance">
          {title}
        </h1>
        {description && (
          <p className="text-base lg:text-lg text-muted-foreground leading-relaxed max-w-2xl">
            {description}
          </p>
        )}
      </div>
      {children}
    </div>
  </section>
);
export default PageHeader;
