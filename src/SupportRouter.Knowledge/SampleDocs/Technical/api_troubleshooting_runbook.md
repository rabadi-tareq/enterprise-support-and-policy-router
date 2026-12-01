# API Troubleshooting Runbook

## Authentication Errors
A 401 response means the API key is missing, expired or revoked. Confirm the key is sent in the Authorization header as a bearer token and that it has not been rotated. A 403 response means the key is valid but lacks the required scope; request the scope from an account administrator.

## Timeouts and 5xx Errors
Requests that exceed 30 seconds are cancelled and return a 504 gateway timeout. Retry idempotent requests with exponential backoff starting at 1 second. If 5xx errors persist for more than 5 minutes, check the status page and open a priority-2 incident with the request id from the response headers.

## Webhook Delivery Failures
Webhooks are retried 8 times over 24 hours with exponential backoff. The receiving endpoint must return a 2xx status within 10 seconds. Verify the webhook signature header before processing the payload and make handlers idempotent because events can be delivered more than once.
