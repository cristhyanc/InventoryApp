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

export const FEEDBACK_SUBMIT_NETWORK_MESSAGE =
  "We couldn't reach the server, so your feedback may not have been sent. It's still here - please try again.";

export const FEEDBACK_SUBMIT_ERROR_MESSAGE =
  "Something went wrong and your feedback wasn't sent. It's still here - please try again.";

export const FEEDBACK_ERROR_SUMMARY_HEADING = 'Please check your feedback';

/**
 * The throttled answer (`429`). The API counts its limits over a rolling hour, so without a usable
 * `Retry-After` an hour is the longest the wait can be. A cross-origin API answer only exposes that
 * header when the API lists it in `Access-Control-Expose-Headers`, so the fallback is the common case
 * in a deployment where the API is on another origin.
 */
export function throttledMessage(retryAfterSeconds: number | null): string {
  const lead = 'Too much feedback has been sent from here recently, so this was not sent.';
  if (retryAfterSeconds === null) {
    return `${lead} Please try again in an hour. Your feedback is still here.`;
  }
  const minutes = Math.max(1, Math.ceil(retryAfterSeconds / 60));
  const wait = minutes === 1 ? 'a minute' : `${minutes} minutes`;
  return `${lead} Please try again in ${wait}. Your feedback is still here.`;
}
