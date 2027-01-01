import { useId } from "react";
import { Button } from "@cove-extensions/ui-shared";
import { navigateToUrl } from "@cove/runtime/components";

import { downloadsNeedADecision, REVIEW, STUCK_DOWNLOADS_HREF } from "../../common/ui/copy";
import { NOTICE_TITLE_CLASS, NoticeBox } from "../../common/ui/NoticeBox";

/** Says at the top of the settings page that downloads wait for the user. */
export function StuckDownloadsBar({ count }: Readonly<{ count: number }>) {
  const titleId = useId();
  return (
    <NoticeBox
      titleId={titleId}
      text={
        <h3 id={titleId} className={NOTICE_TITLE_CLASS}>
          {downloadsNeedADecision(count)}
        </h3>
      }
    >
      <Button
        className="justify-center"
        onClick={() => {
          void navigateToUrl(STUCK_DOWNLOADS_HREF);
        }}
      >
        {REVIEW}
      </Button>
    </NoticeBox>
  );
}
