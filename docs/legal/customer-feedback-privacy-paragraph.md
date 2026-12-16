# Customer feedback privacy disclosure (issue #1429, parent #1424)

**Current status:** proposed, awaiting the owner's approval. Nothing here is published yet; it is
prepared for his review in the pull request that adds it, following the same fallback this
repository used for [the receipt-scanning
paragraph](receipt-scanning-privacy-paragraph.md) when no approved wording existed. If he approves
it as written, it is copied verbatim into the published Privacy Policy at
`frontend/inventory-app/src/app/public/legal/privacy-policy-content.ts` in the same change; if he
changes it, the published copy is what governs and this file is updated to match. It is not legal
advice and has not had legal review.

## Why this is needed now

[Parent] issue #1424 is customer feedback through machine QR codes. Its first child, issue #1411,
added the private, signed-in link an operator turns on for a machine - nothing public-facing exists
yet; the anonymous lookup and submission endpoints are issues #1425 and #1427. The repository
owner's business outcome for this issue is that the Privacy Policy discloses the feature **before**
the public feedback form reaches production, so a member of the public who later scans a machine's
sticker is told what happens to what they send before they send it.

The published Privacy Policy (effective 13 November 2026) covers business users, Nayax, Azure,
Google sign-in and AWS SQS. It says nothing about a member of the public submitting feedback about
one machine, so three of its sections need the following addition.

## The decisions this disclosure rests on

- **What a sender provides:** a message, a star rating and, only if they choose to give one, a
  reply email address - nothing else, and no account.
- **Who receives it:** the business operating the machine the feedback names, through its
  signed-in access to its own data.
- **Who hosts it:** Restockroo, on the same infrastructure as the rest of the service.
- **Retention (decision D6, 14 December 2026):** a reply email address is erased automatically 90
  days after the business marks the feedback item Resolved. The message and rating are not subject
  to that 90-day rule; they are kept as part of the business's own records, the same as any other
  business data.
- **The email provider (decision D5):** not yet adopted. The disclosure below commits to naming the
  provider once one is in use, rather than naming one now.

## The paragraphs

**"Information we collect"** gains a bullet in its existing list:

> A message, a star rating and, if given, a reply email address, submitted by a member of the
> public through the feedback link printed on a machine.

**"Who receives information"** gains a paragraph:

> When a member of the public sends feedback about a machine, Restockroo hosts that message, rating
> and any reply email address, and shows it to the business operating that machine. If we later
> adopt an email delivery provider to send a reply on the sender's behalf, we will name that
> provider here once it is in use.

**"Security and retention"** gains a paragraph:

> A reply email address given with machine feedback is erased automatically 90 days after the
> business marks that feedback Resolved. The message and rating are kept as part of the relevant
> business's records. A feedback sender does not need an account to ask us to delete their message
> or reply email sooner: email admin@restockroo.com.au.

## The effective date

Publishing this disclosure republishes both legal pages under one shared version (the checkbox
wording is "I agree to the Terms of Use and the Privacy Policy", one agreement, one version;
see [docs/design/restockroo-legal-pages.md](../design/restockroo-legal-pages.md)). Neither the
Terms of Use text nor any other Privacy Policy section changes in this issue - only the three
paragraphs above are new - but the shared effective date and the backend's
`Inventory.Domain.Legal.LegalTerms.CurrentVersion` both move to this publication's date, exactly as
they did for the initial publication in issue #1214, so a stored acceptance can always be read
against the version of the documents it actually agreed to.
