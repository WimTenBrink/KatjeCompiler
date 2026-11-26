#include <stdio.h>
#include <stdint.h>
#include <stddef.h>
extern int rb_crypto_base64_decode(const char*,unsigned char*,size_t,size_t*);
extern int rb_crypto_base64_encode(const unsigned char*,size_t,char*,size_t);
extern int rb_crypto_hex_decode(const char*,unsigned char*,size_t,size_t*);
extern int rb_crypto_hex_encode(const unsigned char*,size_t,char*,size_t);
extern int rb_crypto_sha1(const unsigned char*,size_t,char*,size_t);
extern int rb_crypto_sha256(const unsigned char*,size_t,char*,size_t);
extern int rb_json_encode_string(const char*,char*,size_t);
extern int rb_json_get_boolean(const char*,const char*,int*);
extern int rb_json_get_number(const char*,const char*,double*);
extern int rb_json_get_string(const char*,const char*,char*,size_t);
extern int rb_json_read_file(const char*,char*,size_t);
extern int rb_json_write_file(const char*,const char*);
extern int rb_json_write_string_file(const char*,const char*,const char*);
extern uint32_t rb_crypto_crc32(const unsigned char*,size_t);

uint8_t plm_document[512];
uint8_t plm_name[128];
uint8_t plm_encoded[256];
uint8_t plm_decoded[128];
uint8_t plm_digest1[65];
uint8_t plm_digest256[65];
int32_t plm_status;
int32_t plm_decoded_length;
double plm_amount;
int32_t plm_enabled;
uintptr_t plm_checksum;

double plm_json_value_1;
int plm_json_status_1;
int plm_json_value_2;
int plm_json_status_2;
size_t plm_crypto_size_3;
int plm_crypto_status_3;
size_t plm_crypto_size_4;
int plm_crypto_status_4;

int main(void)
{
    plm_status = (int32_t)(rb_json_read_file("sample.json",(char*)plm_document,(size_t)(512)));
    plm_status = (int32_t)(rb_json_get_string((const char*)plm_document,"text",(char*)plm_name,(size_t)(128)));
    plm_status = (int32_t)(((plm_json_status_1 = 0), (plm_json_value_1 = 0), (plm_json_status_1 = rb_json_get_number((const char*)plm_document,"amount",&plm_json_value_1)), (plm_amount = (double)plm_json_value_1), plm_json_status_1));
    plm_status = (int32_t)(((plm_json_status_2 = 0), (plm_json_value_2 = 0), (plm_json_status_2 = rb_json_get_boolean((const char*)plm_document,"enabled",&plm_json_value_2)), (plm_enabled = (int32_t)plm_json_value_2), plm_json_status_2));
    plm_status = (int32_t)(rb_json_encode_string((const char*)plm_name,(char*)plm_encoded,(size_t)(256)));
    plm_status = (int32_t)(rb_json_write_file("sample-copy.json",(const char*)plm_document));
    plm_status = (int32_t)(rb_json_write_string_file("sample-value.json","text",(const char*)plm_name));
    plm_status = (int32_t)(rb_crypto_sha1((const unsigned char*)plm_name,(size_t)(4),(char*)plm_digest1,(size_t)(65)));
    plm_status = (int32_t)(rb_crypto_sha256((const unsigned char*)plm_name,(size_t)(4),(char*)plm_digest256,(size_t)(65)));
    plm_status = (int32_t)(rb_crypto_base64_encode((const unsigned char*)plm_name,(size_t)(4),(char*)plm_encoded,(size_t)(256)));
    plm_status = (int32_t)(((plm_crypto_size_3 = 0), (plm_crypto_status_3 = rb_crypto_base64_decode((const char*)plm_encoded,(unsigned char*)((char*)plm_decoded),(size_t)(128),&plm_crypto_size_3)), (plm_decoded_length = (int32_t)plm_crypto_size_3), plm_crypto_status_3));
    plm_status = (int32_t)(rb_crypto_hex_encode((const unsigned char*)plm_name,(size_t)(4),(char*)plm_encoded,(size_t)(256)));
    plm_status = (int32_t)(((plm_crypto_size_4 = 0), (plm_crypto_status_4 = rb_crypto_hex_decode((const char*)plm_encoded,(unsigned char*)((char*)plm_decoded),(size_t)(128),&plm_crypto_size_4)), (plm_decoded_length = (int32_t)plm_crypto_size_4), plm_crypto_status_4));
    plm_checksum = (uintptr_t)(rb_crypto_crc32((const unsigned char*)plm_name,(size_t)(4)));
    (void)printf("%s", "JSON text: ");
    (void)printf("%s", (const char*)plm_name);
    (void)printf("%s", ", amount: ");
    (void)printf("%.17g", plm_amount);
    (void)printf("%s", ", enabled: ");
    (void)printf("%d", plm_enabled);
    (void)printf("%s", ", CRC32: ");
    (void)printf("%llu", (unsigned long long)(plm_checksum));
    (void)printf("\n");
    return 0;
}
