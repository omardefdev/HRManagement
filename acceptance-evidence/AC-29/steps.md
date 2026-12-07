# AC-29 presigned link: the owner's only, at most five minutes, works before and is refused after its expiry (SEC-003)

- Persona: `a-file-custodian`
- Correlation ID: `ccc259c0-8f77-4811-a877-bcc58ecf2370`
- HTTP observations: `5`

## Observed requests

- `POST /api/files` -> `201`
- `GET /api/files/889adcbc-afa6-4aef-9481-5713ccfac5ae/presigned-url?expiryMinutes=1` -> `200`
- `GET /api/files/889adcbc-afa6-4aef-9481-5713ccfac5ae/presigned-url` -> `404`
- `GET /api/files/links/ODg5YWRjYmNhZmE2NGFlZjk0ODE1NzEzY2NmYWM1YWUuMTc5NjY4MDEyMg.5cDvtQQn8AwJSfMzKv1sIKYxlRWRgl8yjhGBD4wVV60` -> `200`
- `GET /api/files/links/ODg5YWRjYmNhZmE2NGFlZjk0ODE1NzEzY2NmYWM1YWUuMTc5NjY4MDEyMg.5cDvtQQn8AwJSfMzKv1sIKYxlRWRgl8yjhGBD4wVV60` -> `403`
