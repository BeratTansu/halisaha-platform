using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Halisaha.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Oyuncu kodu (Dilim 10). EF'in ürettiği hâli (NOT NULL, varsayılan "" + unique index) mevcut profiller varken
    /// çalışmaz: hepsi "" olur, index ikinci satırda patlar. Bu yüzden elle üç adım: kolon boş olabilir eklenir, mevcut
    /// her profile kod üretilir, sonra NOT NULL ve unique index. Yeni profiller kodu domain'den alır (PlayerCodes.New).
    /// </summary>
    public partial class AddPlayerCode : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Code",
                table: "PlayerProfiles",
                type: "character(8)",
                fixedLength: true,
                maxLength: 8,
                nullable: true);

            // Mevcut profiller: gen_random_uuid() kriptografik rastgele (PostgreSQL 13+, eklenti gerekmez). UUID v4'te
            // 6. ve 8. baytın bir kısmı sabit; yalnızca tamamen rastgele baytlar (0–5, 10–11) kullanılır. 256, 32'ye tam
            // bölündüğü için "bayt % 32" harfler arasında eşit dağılır. Çakışma olursa o profil için yeniden üretilir.
            migrationBuilder.Sql("""
                DO $$
                DECLARE
                    alphabet constant text := '23456789ABCDEFGHJKLMNPQRSTUVWXYZ';
                    positions constant int[] := ARRAY[0, 1, 2, 3, 4, 5, 10, 11];
                    profile record;
                    bytes bytea;
                    candidate text;
                    i int;
                BEGIN
                    FOR profile IN SELECT "UserId" FROM "PlayerProfiles" LOOP
                        LOOP
                            bytes := uuid_send(gen_random_uuid());
                            candidate := '';
                            FOREACH i IN ARRAY positions LOOP
                                candidate := candidate || substr(alphabet, 1 + get_byte(bytes, i) % 32, 1);
                            END LOOP;
                            EXIT WHEN NOT EXISTS (SELECT 1 FROM "PlayerProfiles" WHERE "Code" = candidate);
                        END LOOP;
                        UPDATE "PlayerProfiles" SET "Code" = candidate WHERE "UserId" = profile."UserId";
                    END LOOP;
                END $$;
                """);

            migrationBuilder.AlterColumn<string>(
                name: "Code",
                table: "PlayerProfiles",
                type: "character(8)",
                fixedLength: true,
                maxLength: 8,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character(8)",
                oldFixedLength: true,
                oldMaxLength: 8,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_PlayerProfiles_Code",
                table: "PlayerProfiles",
                column: "Code",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PlayerProfiles_Code",
                table: "PlayerProfiles");

            migrationBuilder.DropColumn(
                name: "Code",
                table: "PlayerProfiles");
        }
    }
}
