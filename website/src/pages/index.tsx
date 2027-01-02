import type { ReactNode } from "react";
import Link from "@docusaurus/Link";
import useBaseUrl from "@docusaurus/useBaseUrl";
import useDocusaurusContext from "@docusaurus/useDocusaurusContext";
import Heading from "@theme/Heading";
import Layout from "@theme/Layout";
import renamerShot from "../../../extensions/Renamer/docs/img/live-preview.jpg";
import researchShot from "../../../extensions/ResearchAfterScan/docs/img/before-after.jpg";
import whisparrShot from "../../../extensions/WhisparrSync/docs/img/missing-scenes.jpg";
import type { ExtensionFields } from "../types/extensions";
import styles from "./index.module.css";

type Extension = {
  name: string;
  summary: string;
  facts: string[];
  image: string;
  imageAlt: string;
  id: string;
};

// One entry per extension, in the order the home page lists them.
const extensions: Extension[] = [
  {
    name: "Renamer",
    summary:
      "Renames your files from their metadata, either automatically when you save a change or when you run it. It can also sort them into folders, such as one per studio and year.",
    facts: ["Videos, images, audio and text documents", "Dry run first, undo for 7 days"],
    image: renamerShot,
    imageAlt:
      "Renamer's live preview: a file's old name crossed out above the new name built from its metadata.",
    id: "renamer",
  },
  {
    name: "Whisparr Sync",
    summary:
      "Use Whisparr from inside Cove: monitor studios, performers and scenes, find the scenes you are missing, and get the downloads added to your library.",
    facts: ["Works with Whisparr v5", "Your own files stay where they are"],
    image: whisparrShot,
    imageAlt: "The Missing tab of a studio in Cove, with a card for each scene the library lacks.",
    id: "whisparr-sync",
  },
  {
    name: "Research After Scan",
    summary:
      "Runs Cove's Research after every scan. It looks up the videos that have no match yet and fills in their title, date, studio, performers and tags.",
    facts: ["No settings of its own", "Keeps the details you already have"],
    image: researchShot,
    imageAlt:
      "The same video before and after a scan: first only a file name, then a title, date, studio, performers and cover.",
    id: "research-after-scan",
  },
];

const steps = [
  {
    title: "Install from Cove",
    body: "Select the gear icon at the top right of Cove, then Extensions → Discover. Search for the extension and select Install.",
  },
  {
    title: "Follow its quick start",
    body: "Open it from the extension's card above. It covers install, setup and a first run.",
  },
  {
    title: "Find a setting or a fix",
    body: "Each extension has a troubleshooting page. Renamer and Whisparr Sync also have a settings reference.",
  },
];

export default function Home(): ReactNode {
  const baseUrl = useBaseUrl("/");
  const { siteConfig } = useDocusaurusContext();
  const { extensions: fields } = siteConfig.customFields as ExtensionFields;
  return (
    <Layout
      title="Cove Extensions"
      description="Community extensions that add features to the Cove media library."
    >
      <header className={styles.hero}>
        <div className="container">
          <p className={styles.eyebrow}>Community project</p>
          <h1 className={styles.title}>Extensions for Cove</h1>
          <p className={styles.lead}>
            Extensions for the self-hosted <a href="https://yourcove.net">Cove</a> media library.
            Each one has its own guides, and installs from Cove&apos;s Discover page once it is
            released.
          </p>
          <div className={styles.actions}>
            <Link className="button button--primary button--lg" href="#extensions">
              Browse extensions
            </Link>
            <Link className="button button--secondary button--lg" to="/contributing">
              Build an extension
            </Link>
          </div>
        </div>
      </header>

      <main className="container">
        <section className={styles.section} aria-labelledby="extensions">
          <Heading as="h2" id="extensions">
            Extensions
          </Heading>
          <div className={styles.grid}>
            {extensions.map((extension) => (
              <article key={extension.name} className={styles.extension}>
                <Link to={`/extensions/${extension.id}`} className={styles.shot}>
                  <img src={extension.image} alt={extension.imageAlt} loading="lazy" />
                </Link>
                <div className={styles.extensionBody}>
                  <h3 className={styles.extensionName}>
                    <img src={`${baseUrl}img/${extension.id}.svg`} alt="" />
                    {extension.name}
                    {!fields[extension.id].released && (
                      <span className={styles.status}>Not released yet</span>
                    )}
                  </h3>
                  <p>{extension.summary}</p>
                  <ul className={styles.facts}>
                    {extension.facts.map((fact) => (
                      <li key={fact}>{fact}</li>
                    ))}
                  </ul>
                  <div className={styles.links}>
                    <Link
                      className="button button--primary"
                      to={`/extensions/${extension.id}/quick-start`}
                    >
                      Quick start
                    </Link>
                    <Link className="button button--secondary" to={`/extensions/${extension.id}`}>
                      See what it does
                    </Link>
                  </div>
                </div>
              </article>
            ))}
          </div>
        </section>

        <section className={styles.section} aria-labelledby="how-heading">
          <h2 id="how-heading">How it works</h2>
          <ol className={styles.steps}>
            {steps.map((step) => (
              <li key={step.title}>
                <h3>{step.title}</h3>
                <p>{step.body}</p>
              </li>
            ))}
          </ol>
        </section>

        <p className={styles.notice}>
          These extensions are maintained by{" "}
          <a href="https://github.com/alextomas955">alextomas955</a>. They are not affiliated with,
          or endorsed by, the Cove project.
        </p>
      </main>
    </Layout>
  );
}
