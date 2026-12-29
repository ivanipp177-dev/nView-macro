LicenseIssuer — выдача лицензий nView-macro (ECDSA P-256).

ЭТА ПАПКА — ТОЛЬКО КОНТУР РАЗРАБОТЧИКА. В репозиторий приложения и в поставку
не входит; приватные ключи не коммитить ни при каких обстоятельствах.

Сборка (папка должна лежать в корне клона репозитория, рядом с src/):
  dotnet build LicenseIssuer

Команды:
  keygen <private.pem> [public.pem]
      Новая ключевая пара; приватный PEM шифруется паролем (не короче 8 символов).
  issue --key private.pem --serial S1,S2 --customer "Название" --edition Standard
      --features edf,autocalibration,export,print
      --expires 2027-12-31 | never | --days N (жёсткий потолок, N дней от генерации)
      --activate-days N --valid-days M (активировать в течение N дней после выпуска;
          действует M дней после первой активации, но не позже потолка)
      --out license.txt
  verify --license license.txt --pub public.pem [--serial ТЕКУЩИЙ_СЕРИЙНИК]

Пароль приватного ключа: запрос в консоли либо переменная окружения
NVIEW_LICENSE_KEY_PASSWORD.

Перед выпуском: сгенерировать СВОЮ пару (keygen), публичный ключ вставить в
src/MicroLab.App/Licensing/LicensePublicKey.cs, пересобрать приложение.
Потеря приватного ключа = перевыпуск всех лицензий под новым ключом
и обновление приложения у клиентов.
