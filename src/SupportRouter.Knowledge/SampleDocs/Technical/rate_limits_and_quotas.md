# Rate Limits and Quotas

## Default Rate Limits
The default API rate limit is 600 requests per minute per API key. Requests above the limit receive a 429 response with a Retry-After header. Burst traffic of up to 100 requests per second is tolerated for 10 seconds.

## Raising Limits
Enterprise customers can request a higher limit through their technical account manager. Requests need the expected peak requests per minute, the endpoints involved and the business reason. Limit increases are normally applied within 2 business days.

## Pagination
List endpoints return at most 100 items per page. Use the next_cursor value from the response to fetch the following page. Cursors expire after 15 minutes.
