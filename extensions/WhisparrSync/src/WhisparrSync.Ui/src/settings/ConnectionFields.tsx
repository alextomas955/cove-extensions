/**
 * The connection's own fields and what the last test of them answered, drawn by the first-run step
 * and by the connection controls.
 *
 * The API key travels in only. No prop can carry a stored key, so the pill reports presence and
 * never a value.
 */
import { useId, useState } from "react";
import { Field, StatusText, TextInput } from "@cove-extensions/ui-shared";

import type { WhisparrSyncSettingsView } from "../wire";
import { RefusalNotice } from "../common/ui/RefusalNotice";
import { Disclosure } from "./Disclosure";
import {
  CONNECT_ADDRESS,
  CONNECT_ADDRESS_HELPER,
  CONNECT_API_KEY,
  CONNECT_API_KEY_FOR_NEW_ADDRESS,
  CONNECT_API_KEY_HELPER,
  CONNECT_API_KEY_REENTER,
  CONNECT_API_KEY_WHERE,
  CONNECT_CLEAR_STORED_KEY,
  CONNECT_KEEP_STORED_KEY,
  CONNECT_STORED_ADDRESS_HELPER,
  CONNECT_WEB_ADDRESS,
  CONNECT_WEB_ADDRESS_HELPER,
  CONNECT_WEB_ADDRESS_SUMMARY,
  KEY_WILL_BE_REMOVED_ON_SAVE,
} from "./settingsCopy";
import { isAddressEdit, isBareName, webAddressRefusal } from "./addressLogic";
import { invalidFieldOf } from "./connectLogic";
import { isFirstRun } from "./settingsDraftLogic";
import type { UseSettingsDraft } from "./useSettingsDraft";
import { KeyField } from "./KeyField";

export interface ConnectionFieldsProps {
  settings: WhisparrSyncSettingsView;
  form: UseSettingsDraft;
}

export function ConnectionFields({
  settings,
  form,
  resultId,
}: Readonly<
  ConnectionFieldsProps & {
    /** The id of the test answer, which describes the field it blames. */
    resultId: string;
  }
>) {
  const { draft } = form;
  const { keyIsSet } = settings.connection;
  const invalid = invalidFieldOf(form.testPress);
  const webAddressErrorId = useId();
  const removalId = useId();
  // Read as the field is left, so the disclosure does not open and close while a name is typed.
  const [leftAddress, setLeftAddress] = useState(draft.address);
  const webAddressError = webAddressRefusal(draft.webAddress);
  // The server keeps a stored key only for the address it was entered for.
  const keyIsKept = keyIsSet && !isAddressEdit(settings.connection.address, draft.address);
  let keyHelper: string | undefined = CONNECT_API_KEY_WHERE;
  // The notice of the removal stands in the place of the help, which would contradict it.
  if (draft.keyCleared) keyHelper = undefined;
  else if (invalid === "key") keyHelper = CONNECT_API_KEY_REENTER;
  else if (keyIsSet)
    keyHelper = keyIsKept ? CONNECT_API_KEY_HELPER : CONNECT_API_KEY_FOR_NEW_ADDRESS;

  return (
    <>
      <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
        <div
          onBlur={() => {
            setLeftAddress(draft.address);
          }}
        >
          <Field
            label={CONNECT_ADDRESS}
            helper={isFirstRun(settings) ? CONNECT_ADDRESS_HELPER : CONNECT_STORED_ADDRESS_HELPER}
          >
            {(id, helperId) => (
              <TextInput
                id={id}
                describedBy={idList(helperId, invalid === "address" ? resultId : undefined)}
                invalid={invalid === "address" ? true : undefined}
                value={draft.address}
                onChange={form.editAddress}
              />
            )}
          </Field>
        </div>

        <div>
          <Field label={CONNECT_API_KEY} helper={keyHelper}>
            {(id, helperId) => (
              <KeyField
                id={id}
                describedBy={idList(
                  helperId,
                  draft.keyCleared ? removalId : undefined,
                  invalid === "key" ? resultId : undefined,
                )}
                invalid={invalid === "key"}
                value={draft.apiKey}
                // A refused key is not one to keep, so the stored-key pill is not drawn beside it.
                keyIsSet={keyIsKept && invalid !== "key" && !draft.keyCleared}
                onChange={form.editKey}
              />
            )}
          </Field>
          {isFirstRun(settings) ? null : (
            <div className="mt-1 space-y-1">
              {/* What the next save would do to the key, which is not what is stored. */}
              {draft.keyCleared ? (
                <div id={removalId}>
                  <RefusalNotice reason={KEY_WILL_BE_REMOVED_ON_SAVE} coveLinks />
                </div>
              ) : null}
              <button
                type="button"
                className="text-xs text-accent hover:underline"
                onClick={() => {
                  form.clearStoredKey(!draft.keyCleared);
                }}
              >
                {draft.keyCleared ? CONNECT_KEEP_STORED_KEY : CONNECT_CLEAR_STORED_KEY}
              </button>
            </div>
          )}
        </div>
      </div>

      <Disclosure
        summary={CONNECT_WEB_ADDRESS_SUMMARY}
        defaultOpen={settings.webAddress !== "" || isBareName(leftAddress)}
      >
        <Field label={CONNECT_WEB_ADDRESS} helper={CONNECT_WEB_ADDRESS_HELPER}>
          {(id, helperId) => (
            <TextInput
              id={id}
              describedBy={idList(
                helperId,
                webAddressError === null ? undefined : webAddressErrorId,
              )}
              invalid={webAddressError === null ? undefined : true}
              value={draft.webAddress}
              onChange={(webAddress) => {
                form.edit({ webAddress });
              }}
            />
          )}
        </Field>
        {webAddressError === null ? null : (
          <p id={webAddressErrorId} className="mt-1">
            <StatusText kind="error">{webAddressError}</StatusText>
          </p>
        )}
      </Disclosure>
    </>
  );
}

// The ids that describe a field, as `aria-describedby` takes them, or undefined where there are none.
function idList(...ids: readonly (string | undefined)[]): string | undefined {
  const present = ids.filter((id) => id !== undefined);
  return present.length === 0 ? undefined : present.join(" ");
}
