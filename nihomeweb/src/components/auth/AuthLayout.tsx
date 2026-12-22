import type { ReactNode } from "react";
import Layout from "@/components/layout/Layout";

export default function AuthLayout({ children }: { children: ReactNode }) {
  return (
    <Layout>
      <section className="container-custom grid min-h-[85svh] items-center gap-12 pb-16 pt-28 lg:grid-cols-2">
        <div className="mx-auto w-full max-w-md break-words">{children}</div>
        <img
          src="/images/projects/project-bma.jpg"
          alt=""
          className="hidden aspect-square w-full rounded-xl bg-muted object-cover lg:block"
        />
      </section>
    </Layout>
  );
}
