import { useId, useState } from "react";
import { Field, StatusText, TextInput } from "@cove-extensions/ui-shared";

import type { WhisparrSyncSettingsView } from "../../wire";
import { RefusalNotice } from "../../common/ui/RefusalNotice";
import { Disclosure } from "../Disclosure";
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
  CONNECT_WEB_ADDRESS_HELPER,
  CONNECT_WEB_ADDRESS_SUMMARY,
  KEY_WILL_BE_REMOVED_ON_SAVE,
  webAddressNeeded,
} from "./connectionCopy";
import { RESUME_THE_OLD_ONE_FIRST } from "../pausing/pauseCopy";
import { CONNECT_WEB_ADDRESS } from "../settingsCopy";
import { addressOnPageHost, isAddressEdit, webAddressRefusal } from "../address";
import { invalidFieldOf } from "./connectionTest";
import { isFirstRun } from "../settingsDraft";
import type { UseSettingsDraft } from "../useSettingsDraft";
import { KeyField } from "./KeyField";

export interface ConnectionFieldsProps {
  settings: WhisparrSyncSettingsView;
  form: UseSettingsDraft;
  /** Whether Cove holds a pause of Whisparr's downloads. */
  pauseIsHeld: boolean;
}

export function ConnectionFields({
  settings,
  form,
  pauseIsHeld,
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
  const webAddressNeededId = useId();
  const removalId = useId();
  // Held while the field has the focus, so nothing opens or closes while a name is typed.
  const [heldAddress, setHeldAddress] = useState<string | null>(null);
  const linkAddress = heldAddress ?? draft.address;
  const openableAddress = addressOnPageHost(linkAddress, window.location.hostname);
  const needsWebAddress = openableAddress !== null && draft.webAddress.trim() === "";
  const webAddressError = webAddressRefusal(draft.webAddress);
  const addressIsEdited = isAddressEdit(settings.connection.address, draft.address);
  let addressHelper = isFirstRun(settings) ? CONNECT_ADDRESS_HELPER : CONNECT_STORED_ADDRESS_HELPER;
  if (pauseIsHeld && addressIsEdited) addressHelper = RESUME_THE_OLD_ONE_FIRST;
  // The server keeps a stored key only for the address it was entered for.
  const keyIsKept = keyIsSet && !addressIsEdited;
  // The help would contradict the notice of the removal.
  const keyHelper = draft.keyCleared
    ? undefined
    : keyHelp({ isRefused: invalid === "key", isSet: keyIsSet, isKept: keyIsKept });

  return (
    <>
      <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
        <div onFocus={() => setHeldAddress(draft.address)} onBlur={() => setHeldAddress(null)}>
          <Field label={CONNECT_ADDRESS} helper={addressHelper}>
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
              {draft.keyCleared ? (
                <div id={removalId}>
                  <RefusalNotice reason={KEY_WILL_BE_REMOVED_ON_SAVE} />
                </div>
              ) : null}
              <button
                type="button"
                className="min-h-11 text-xs text-accent hover:underline sm:min-h-0"
                onClick={() => form.clearStoredKey(!draft.keyCleared)}
              >
                {draft.keyCleared ? CONNECT_KEEP_STORED_KEY : CONNECT_CLEAR_STORED_KEY}
              </button>
            </div>
          )}
        </div>
      </div>

      <Disclosure
        summary={CONNECT_WEB_ADDRESS_SUMMARY}
        defaultOpen={settings.webAddress !== "" || openableAddress !== null}
      >
        <Field label={CONNECT_WEB_ADDRESS} helper={CONNECT_WEB_ADDRESS_HELPER}>
          {(id, helperId) => (
            <TextInput
              id={id}
              describedBy={idList(
                helperId,
                webAddressError === null ? undefined : webAddressErrorId,
                needsWebAddress ? webAddressNeededId : undefined,
              )}
              invalid={webAddressError === null ? undefined : true}
              value={draft.webAddress}
              onChange={(webAddress) => form.edit({ webAddress })}
            />
          )}
        </Field>
        {webAddressError === null ? null : (
          <p id={webAddressErrorId} className="mt-1">
            <StatusText kind="error">{webAddressError}</StatusText>
          </p>
        )}
        {needsWebAddress ? (
          <div id={webAddressNeededId} className="mt-1">
            <RefusalNotice reason={webAddressNeeded(linkAddress.trim(), openableAddress)} />
          </div>
        ) : null}
      </Disclosure>
    </>
  );
}

function keyHelp({
  isRefused,
  isSet,
  isKept,
}: Readonly<{ isRefused: boolean; isSet: boolean; isKept: boolean }>): string {
  if (isRefused) return CONNECT_API_KEY_REENTER;
  if (!isSet) return CONNECT_API_KEY_WHERE;
  return isKept ? CONNECT_API_KEY_HELPER : CONNECT_API_KEY_FOR_NEW_ADDRESS;
}

// `aria-describedby` takes undefined, not an empty string, where nothing describes the field.
function idList(...ids: readonly (string | undefined)[]): string | undefined {
  const present = ids.filter((id) => id !== undefined);
  return present.length === 0 ? undefined : present.join(" ");
}
