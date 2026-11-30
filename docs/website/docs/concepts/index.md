# Concepts

Why Grant works the way it does.

## The browser never holds a token

Grant's web host is a *backend for frontend*: it signs users in with OpenID
Connect, keeps the tokens server side, and gives the browser a session cookie
that scripts cannot read (`HttpOnly`) and other sites cannot send
(`SameSite=Strict`). A stolen script in the page cannot steal a token that is
not there.

## Every change has an author

Every record carries who created it and who changed it last, with the time,
stamped in one place from the signed-in user's identity. Nothing a handler
forgets can leave a change without an author.

## Modules, not services

Grant is one deployable application made of modules (Inventory, Access, Audit,
Credentials), each with its own data. Modules only know each other's contracts,
so one can become a separate service the day it needs to scale or ship on its
own. See [the architecture](https://github.com/AdCodicem/grant/blob/main/docs/architecture.md).
