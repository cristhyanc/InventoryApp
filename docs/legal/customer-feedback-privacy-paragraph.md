# Customer feedback privacy disclosure (issue #1429, parent #1424)

**Current status:** issue #1429 (PR #1432) added this disclosure to the Privacy Policy at
`frontend/inventory-app/src/app/public/legal/privacy-policy-content.ts`. Issue #1433 then replaced
the "Who receives information" paragraph, because the owner decided on 17 December 2026 that
Restockroo sends **no** email about feedback; the replacement is proposed for his approval in the
pull request that makes it. If he changes it there, the published copy is what governs and this file
is updated to match. It is not legal advice and has not had legal review.

## Why this is needed now

[Parent] issue #1424 is customer feedback through machine QR codes. Its first child, issue #1411,
added the private, signed-in link an operator turns on for a machine - nothing public-facing exists
yet. The anonymous lookup and submission API is issue #1425, the public form that uses it is issue
#1412. (Issue #1427, an email-sending foundation for operator notices, was closed as not planned
on 17 December 2026, and issue #1414 became a Dashboard alert.) The repository owner's business outcome for this issue is that the Privacy Policy discloses
the feature **before** the public feedback form reaches production, so a member of the public who
later scans a machine's sticker is told what happens to what they send before they send it.

The published Privacy Policy (effective 13 November 2026) covers business users, Nayax, Azure,
Google sign-in and AWS SQS. It says nothing about a member of the public submitting feedback about
one machine, so three of its sections need the following addition.

## The decisions this disclosure rests on

- **What a sender provides (the approved submission contract of issue #1425):** the feedback
  category, the message, and - optional - a star rating, the machine selection code the feedback is
  about and a reply email address; a product name is required when the category is a suggestion. No
  account, and nothing else.
- **Who receives it:** the business operating the machine the feedback names, through its
  signed-in access to its own data.
- **Who hosts it:** Restockroo, on the same infrastructure as the rest of the service.
- **Retention (decision D6, 14 December 2026):** a reply email address is erased automatically 90
  days after the business marks the feedback item Resolved. The rest of the feedback - category,
  message, rating, selection code and product name - is not subject to that 90-day rule; it is kept
  as part of the business's own records, the same as any other business data.
- **No email about feedback (owner's decision, 17 December 2026, issue #1433):** Restockroo sends
  no email about feedback to anyone - not to the business and not to the sender - and uses no email
  provider for it. Issue #1427 (the email foundation, which had chosen Azure Communication Services
  Email) is closed as not planned, and issue #1414 is a Dashboard alert instead. The business sees
  new feedback when it signs in.
- **The reply email address is kept (same day's decision on issue #1425):** where a sender gives
  one, it is shown to the business so the business can reply by hand from its own mailbox if it
  chooses. Restockroo does not use it to send anything. There is no "reply on the sender's behalf"
  flow anywhere in the approved design.

## The paragraphs

**"Information we collect"** gains a bullet in its existing list:

> Feedback about a machine, sent by a member of the public through the link printed on that
> machine: the kind of feedback it is, their message and, where they give them, a star rating, the
> machine selection code the feedback is about and a reply email address. A suggestion also includes
> the name of the product being suggested. No account is needed to send feedback.

**"Who receives information"** gains a paragraph:

> When a member of the public sends feedback about a machine, Restockroo hosts that feedback and
> shows it to the business operating that machine. The business sees new feedback when it signs in
> to Restockroo. Restockroo does not send any email about feedback, to the business or to the
> sender. Where the sender gives a reply email address, it is shown to that business so it can reply
> directly from its own email if it chooses; Restockroo does not use that address to send anything.

**"Security and retention"** gains a paragraph:

> A reply email address given with machine feedback is erased automatically 90 days after the
> business marks that feedback Resolved. The rest of that feedback is kept as part of the relevant
> business's records: the kind of feedback, the message, any star rating, selection code and product
> name. A feedback sender does not need an account to ask us to delete their feedback or reply email
> sooner: email admin@restockroo.com.au.

## The effective date

Publishing this disclosure republishes both legal pages under one shared version (the checkbox
wording is "I agree to the Terms of Use and the Privacy Policy", one agreement, one version;
see [docs/design/restockroo-legal-pages.md](../design/restockroo-legal-pages.md)). Neither the
Terms of Use text nor any other Privacy Policy section changes in this issue - only the three
paragraphs above are new - but the shared effective date and the backend's
`Inventory.Domain.Legal.LegalTerms.CurrentVersion` both move to this publication's date, exactly as
they did for the initial publication in issue #1214, so a stored acceptance can always be read
against the version of the documents it actually agreed to.

Issue #1429 moved that shared date to 16 December 2026. Issue #1433's replacement of the "Who
receives information" paragraph moves it again, to 22 December 2026, for the same reason; no other
section of either page changes.
