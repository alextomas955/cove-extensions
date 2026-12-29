import { Children, type ReactNode } from "react";
import Link from "@docusaurus/Link";
import useBaseUrl from "@docusaurus/useBaseUrl";
import useDocusaurusContext from "@docusaurus/useDocusaurusContext";
import type { ExtensionFields } from "../../types/extensions";
import styles from "./styles.module.css";

type Props = Readonly<{ children: ReactNode }>;

/** The top of an extension's page. `id` is the last part of the page's address. */
export function Hero({ id, children }: Props & Readonly<{ id: string }>): ReactNode {
  const { siteConfig } = useDocusaurusContext();
  const { label, released } = (siteConfig.customFields as ExtensionFields).extensions[id];
  const [text, picture] = splitPicture(children);
  return (
    <div className={styles.hero}>
      <p className={styles.name}>
        <img src={useBaseUrl(`img/${id}.svg`)} alt="" />
        {label}
        {!released && <span className={styles.status}>Not released yet</span>}
      </p>
      <div className={styles.intro}>{text}</div>
      <div className={styles.actions}>
        <Link className="button button--primary button--lg" to={`/extensions/${id}/quick-start`}>
          {released ? "Get started" : "Read the quick start"}
        </Link>
        <a className="button button--secondary button--lg" href="#what-you-need">
          What you need
        </a>
      </div>
      {picture}
    </div>
  );
}

/** One feature: the text at the left and the picture, which comes last, at the right. */
export function Feature({ children }: Props): ReactNode {
  const [text, picture] = splitPicture(children);
  return (
    <section className={styles.feature}>
      <div>{text}</div>
      <div className={styles.picture}>{picture}</div>
    </section>
  );
}

function splitPicture(children: ReactNode): [ReactNode[], ReactNode] {
  const parts = Children.toArray(children).filter((part) => part !== "\n");
  return [parts.slice(0, -1), parts.at(-1)];
}
