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
yet. The anonymous lookup and submission API is issue #1425, the public form that uses it is issue
#1412, and issue #1427 is only the email-sending foundation the operator notices of issue #1414 will
need. The repository owner's business outcome for this issue is that the Privacy Policy discloses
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
- **What email is for (issue #1414, and the foundation in issue #1427):** email notifies the
  machine's **operator** - the business's own opted-in users - that new feedback has arrived, with a
  deliberately restricted payload. Issues #1414 and #1427 exclude customer emails: nothing is sent
  to the feedback sender, and the sender's message, reply email address, rating, product name and
  selection code are not given to the email provider. There is no "reply on the sender's behalf"
  flow anywhere in the approved design.
- **The email provider (decision D5):** Azure Communication Services Email is the provider
  **chosen** in issue #1427. Choosing it is not the same as having it configured and sending: no
  live sending is enabled by this issue or by #1427's foundation, so the disclosure below says the
  chosen provider is not yet in use and commits to recording when it is.

## The paragraphs

**"Information we collect"** gains a bullet in its existing list:

> Feedback about a machine, sent by a member of the public through the link printed on that
> machine: the kind of feedback it is, their message and, where they give them, a star rating, the
> machine selection code the feedback is about and a reply email address. A suggestion also includes
> the name of the product being suggested. No account is needed to send feedback.

**"Who receives information"** gains a paragraph:

> When a member of the public sends feedback about a machine, Restockroo hosts that feedback and
> shows it to the business operating that machine. Where the business has asked to be told about new
> feedback, we notify that business's own users by email. That notice does not contain the sender's
> message, star rating, reply email address, product name or selection code, and we do not email the
> sender. Azure Communication Services Email is the provider we have chosen to deliver those
> notices; it is not yet in use, and we will record here when it is.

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
