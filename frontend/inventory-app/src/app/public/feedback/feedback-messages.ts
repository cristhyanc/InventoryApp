/**
 * The fixed sentences of the public feedback page (issue #1412), in one place so the page, the form
 * and their tests cannot drift apart. None of them repeats anything the customer typed or anything
 * about the business behind the link.
 */

/** The one message every unavailable link gets, whatever the reason - the API's own sentence. */
export const FEEDBACK_UNAVAILABLE_MESSAGE = 'This feedback link is not available.';

export const FEEDBACK_UNAVAILABLE_HINT =
  'The link may have been turned off or replaced. If there is a newer sticker on the machine, scan that one.';

export const FEEDBACK_LOADING_MESSAGE = 'Loading the feedback form…';

export const FEEDBACK_LOOKUP_ERROR_MESSAGE =
  "We couldn't load the feedback form right now. Please try again in a moment.";

export const FEEDBACK_LOOKUP_OFFLINE_MESSAGE =
  "You're offline. The form will load when your connection comes back.";

export const FEEDBACK_CARD_WARNING = 'Never enter card details. Nobody will ask you for your card number here.';

export const FEEDBACK_EMAIL_PRIVACY_NOTE =
  'Only add your email if you would like a reply: the operator of this machine uses it only to reply to this feedback.';

export const FEEDBACK_SENDING_MESSAGE = 'Sending your feedback…';

export const FEEDBACK_SUCCESS_HEADING = 'Thanks, your feedback was sent';

export const FEEDBACK_SUCCESS_MESSAGE = 'The operator of this machine will see it.';

export const FEEDBACK_SUBMIT_OFFLINE_MESSAGE =
  "You're offline, so your feedback hasn't been sent. It's still here - send it again when you're back online.";

/**
 * A definite refusal with no sentence of the server's own (a `400` without a detail). Nothing was
 * stored, so the customer may change the feedback and send it again.
 */
export const FEEDBACK_SUBMIT_ERROR_MESSAGE = "Your feedback couldn't be sent. Please check it and try again.";

/**
 * An uncertain outcome: the request left the device but no definite answer came back (a dropped
 * connection or a server error). The server may already have saved it, and a retry with the same
 * request id is answered with that saved copy, so the feedback is locked and only the identical
 * payload can be sent again.
 */
export const FEEDBACK_SUBMIT_UNCERTAIN_MESSAGE =
  "We couldn't confirm whether your feedback was sent: it may already have been saved. So that it isn't saved twice or changed after saving, it can't be edited now. Please send the same feedback again.";

/** The uncertain outcome while the device is offline: the retry waits for the connection. */
export const FEEDBACK_SUBMIT_UNCERTAIN_OFFLINE_MESSAGE =
  "You're offline, and we couldn't confirm whether your feedback was sent: it may already have been saved. It can't be edited now. When you're back online, send the same feedback again.";

export const FEEDBACK_RETRY_SAME_LABEL = 'Send the same feedback again';

export const FEEDBACK_ERROR_SUMMARY_HEADING = 'Please check your feedback';

/**
 * The throttled answer (`429`). The API counts its limits over a rolling hour, so without a usable
 * `Retry-After` an hour is the longest the wait can be. A cross-origin API answer only exposes that
 * header when the API lists it in `Access-Control-Expose-Headers`, so the fallback is the common case
 * in a deployment where the API is on another origin.
 */
export function throttledMessage(retryAfterSeconds: number | null): string {
  const lead = 'Too much feedback has been sent from here recently, so this was not sent.';
  return `${lead} Please try again in ${retryWait(retryAfterSeconds)}. Your feedback is still here.`;
}

/**
 * A throttled retry after an uncertain outcome. The retry was refused, but the first send may already
 * have been saved, so the message must not say it was not sent. The feedback stays locked, and the
 * customer is told when to send the same feedback again (same `Retry-After` timing and fallback).
 */
export function throttledAfterUncertainMessage(retryAfterSeconds: number | null): string {
  return (
    "We still couldn't confirm whether your feedback was sent: your first try may already have been saved, " +
    'but this retry was refused because too much feedback has been sent from here recently. ' +
    `So that it isn't saved twice or changed after saving, it can't be edited now. ` +
    `Please send the same feedback again in ${retryWait(retryAfterSeconds)}.`
  );
}

/** The wait for a throttled answer: `Retry-After` rounded up to minutes, or an hour without it. */
function retryWait(retryAfterSeconds: number | null): string {
  if (retryAfterSeconds === null) {
    return 'an hour';
  }
  const minutes = Math.max(1, Math.ceil(retryAfterSeconds / 60));
  return minutes === 1 ? 'a minute' : `${minutes} minutes`;
}
