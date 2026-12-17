using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace Ava.WarehouseSource
{
    public sealed class OrderLine
    {
        public string ItemNumber { get; set; }
        public string ItemDescription { get; set; }
        public decimal OrderedQuantity { get; set; }
        public string OrderedUnitSymbol { get; set; }
        public string OrderedInventoryStatusId { get; set; }
        public string ItemBatchNumber { get; set; }
        public string ItemSerialNumber { get; set; }
        public string SourceSystemInventoryOwnerId { get; set; }
        public string ProductConfigurationId { get; set; }
        public string ProductSizeId { get; set; }
        public string ProductColorId { get; set; }
        public string ProductStyleId { get; set; }
        public string ProductVersionId { get; set; }
        public decimal UnderdeliveryPercentage { get; set; }
        public decimal OverdeliveryPercentage { get; set; }
        public string ConsigneeReference { get; set; }
        public string CrossDockSourceId { get; set; }
        public string ConsignerItemNumber { get; set; }

        public OrderLine()
        {
            OrderedQuantity = 1;
            OrderedUnitSymbol = "EA";
            OrderedInventoryStatusId = "Available";
        }
    }
}
